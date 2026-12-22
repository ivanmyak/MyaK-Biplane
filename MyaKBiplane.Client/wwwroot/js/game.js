(function () {
    "use strict";

    const games = new Map();
    const pilotRadius = 9.5;
    const biplaneControlKey = "myakBiplaneControl";
    let strings = {};
    let atlasRequested = false;

    // Атласы грузятся один раз на страницу. Пока их нет, draw* рисуют
    // процедурный запасной вариант — бой не ломается.
    function ensureAtlas() {
        if (atlasRequested || !window.myakAtlas) {
            return;
        }

        atlasRequested = true;
        window.myakAtlas.loadManifest("models/manifest.json").catch((error) => {
            console.warn("MyaKBiplane: атласы моделей не загружены", error);
        });
    }

    function t(key) {
        return strings[key] ?? key;
    }

    // Режим управления бипланом: modern — 2D-стик задаёт курс, classic — руль и газ.
    function readBiplaneControl() {
        try {
            return localStorage.getItem(biplaneControlKey) === "classic"
                ? "classic"
                : "modern";
        } catch (error) {
            return "modern";
        }
    }

    // На тач-устройствах показываем экранные стики и кнопки.
    if (window.matchMedia?.("(pointer: coarse)").matches) {
        document.documentElement.classList.add("has-touch");
    }

    function clamp(value, min, max) {
        return Math.min(max, Math.max(min, value));
    }

    // Приводит угол к диапазону -π..π, чтобы поворот выбирал короткую сторону.
    function normalizeAngle(angle) {
        const twoPi = Math.PI * 2;
        let result = angle % twoPi;

        if (result > Math.PI) {
            result -= twoPi;
        } else if (result < -Math.PI) {
            result += twoPi;
        }

        return result;
    }

    // Дневная палитра в духе пиксельного концепта: насыщенное небо,
    // белые облака, зелёная трава с коричневой землёй и сине-красная башня.
    const palette = {
        skyTop: "#0a9ad8",
        skyMiddle: "#16b9ec",
        skyBottom: "#4bd6f6",
        cloud: "#f0feff",
        treeLine: "rgba(52, 112, 76, 0.5)",
        grass: "#57c62c",
        grassLight: "#8ae650",
        grassDark: "#2f8c1c",
        dirtTop: "#a87446",
        dirtBottom: "#5f3d22",
        dirtSpeck: "rgba(62, 38, 20, 0.35)",
        towerLeft: "#1b7fc4",
        towerLeftLight: "#3fa0dd",
        towerRight: "#d9302f",
        towerRightLight: "#ef5b56",
        towerBase: "#eaf3f7",
        towerSteel: "#26405a",
        towerSteelLight: "#41617f",
        towerGlass: "#bfe9f7",
        towerGlow: "#ffe6a3",
        beacon: "#f2fdff",
        slot0: "#1b7fc4",
        slot1: "#d9302f",
        ink: "rgba(4, 18, 31, 0.68)"
    };

    // Активная палитра подменяется на время отрисовки нуарного прохода,
    // чтобы все функции рисования автоматически брали чёрно-белые тона.
    let activePalette = palette;
    let noirPalette = null;

    function grayColor(value) {
        if (typeof value !== "string") {
            return value;
        }

        let r = 0;
        let g = 0;
        let b = 0;
        let a = 1;

        const hex = value.match(/^#([0-9a-f]{6})$/i);

        if (hex) {
            const number = parseInt(hex[1], 16);
            r = (number >> 16) & 255;
            g = (number >> 8) & 255;
            b = number & 255;
        } else {
            const rgb = value.match(/^rgba?\(([^)]+)\)$/i);

            if (!rgb) {
                return value;
            }

            const parts = rgb[1].split(",").map((part) => parseFloat(part.trim()));
            r = parts[0] || 0;
            g = parts[1] || 0;
            b = parts[2] || 0;
            if (parts.length > 3) {
                a = parts[3];
            }
        }

        const y = Math.round((r * 0.2126) + (g * 0.7152) + (b * 0.0722));
        return a < 1
            ? `rgba(${y}, ${y}, ${y}, ${a})`
            : `rgb(${y}, ${y}, ${y})`;
    }

    function getNoirPalette() {
        if (noirPalette) {
            return noirPalette;
        }

        noirPalette = {
            skyTop: "#0e0e12",
            skyMiddle: "#191920",
            skyBottom: "#2b2b33",
            cloud: "rgba(214, 214, 224, 0.26)",
            treeLine: "rgba(42, 42, 48, 0.7)",
            grass: "#46464d",
            grassLight: "#64646d",
            grassDark: "#2b2b31",
            dirtTop: "#595960",
            dirtBottom: "#2d2d33",
            dirtSpeck: "rgba(0, 0, 0, 0.35)",
            towerLeft: grayColor(palette.slot0),
            towerLeftLight: grayColor(palette.towerLeftLight),
            towerRight: grayColor(palette.slot1),
            towerRightLight: grayColor(palette.towerRightLight),
            towerBase: "#cdcdd4",
            towerSteel: "#222228",
            towerSteelLight: "#3d3d46",
            towerGlass: "#55555f",
            towerGlow: "#d6d2c2",
            beacon: "#e4e4ec",
            slot0: grayColor(palette.slot0),
            slot1: grayColor(palette.slot1),
            ink: "rgba(0, 0, 0, 0.78)",
            noir: true
        };

        return noirPalette;
    }

    const clouds = [];
    for (let i = 0; i < 14; i += 1) {
        clouds.push({
            x: Math.random() * 1600,
            y: 60 + Math.random() * 780,
            radius: 40 + Math.random() * 90,
            speed: 3 + Math.random() * 9,
            alpha: 0.22 + Math.random() * 0.18
        });
    }

    function pathRoundRect(ctx, x, y, width, height, radius) {
        const r = Math.min(radius, width / 2, height / 2);
        ctx.beginPath();
        ctx.moveTo(x + r, y);
        ctx.lineTo(x + width - r, y);
        ctx.quadraticCurveTo(x + width, y, x + width, y + r);
        ctx.lineTo(x + width, y + height - r);
        ctx.quadraticCurveTo(x + width, y + height, x + width - r, y + height);
        ctx.lineTo(x + r, y + height);
        ctx.quadraticCurveTo(x, y + height, x, y + height - r);
        ctx.lineTo(x, y + r);
        ctx.quadraticCurveTo(x, y, x + r, y);
        ctx.closePath();
    }

    function resize(game) {
        const rect = game.canvas.getBoundingClientRect();
        const dpr = window.devicePixelRatio || 1;
        const cssWidth = Math.max(1, rect.width || window.innerWidth);
        const cssHeight = Math.max(1, rect.height || window.innerHeight);

        game.cssWidth = cssWidth;
        game.cssHeight = cssHeight;
        game.canvas.width = Math.max(1, Math.round(cssWidth * dpr));
        game.canvas.height = Math.max(1, Math.round(cssHeight * dpr));

        game.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        game.ctx.imageSmoothingEnabled = true;

        updateView(game, {
            worldWidth: game.view.worldWidth,
            worldHeight: game.view.worldHeight
        });
    }

    // Камера следит за лётчиком: в аппарате — за аппаратом, после катапульты — за пилотом.
    function findCameraTarget(state) {
        if (!state) {
            return null;
        }

        const pilot = (state.pilots || []).find((item) => item.slot === state.yourSlot);

        if (pilot && pilot.state !== "inplane") {
            return { x: pilot.x, y: pilot.y };
        }

        const planes = state.planes || [];
        const own = planes.find((plane) => plane.slot === state.yourSlot && plane.alive)
            || planes.find((plane) => plane.slot === state.yourSlot);

        if (own) {
            return { x: own.x, y: own.y };
        }

        return pilot ? { x: pilot.x, y: pilot.y } : null;
    }

    // Держит центр камеры в мире: за краями не должно появляться пустоты.
    function clampCamera(value, worldSize, viewSize) {
        if (viewSize >= worldSize) {
            return worldSize / 2;
        }

        // Небольшой запас за границей мира, чтобы лётчик не лип к самому краю экрана.
        const slack = Math.min((worldSize - viewSize) / 2, viewSize * 0.12);
        return clamp(value, viewSize / 2 - slack, worldSize - viewSize / 2 + slack);
    }

    function updateCamera(game, worldWidth, worldHeight, scale) {
        const viewWidth = game.cssWidth / scale;
        const viewHeight = game.cssHeight / scale;
        const target = findCameraTarget(game.state);
        const targetX = clampCamera(target ? target.x : worldWidth / 2, worldWidth, viewWidth);
        const targetY = clampCamera(target ? target.y : worldHeight / 2, worldHeight, viewHeight);
        const dt = Math.min(0.1, game.frameDelta || 0.016);
        const follow = 1 - Math.exp(-9 * dt);

        if (!game.camera || (!game.cameraStateReady && game.state)) {
            // До первого снимка камера стоит по центру, а с приходом состояния
            // сразу встаёт на лётчика, без стартового «полёта» кадра.
            game.camera = { x: targetX, y: targetY };
            game.cameraStateReady = !!game.state;
        } else {
            game.camera.x += (targetX - game.camera.x) * follow;
            game.camera.y += (targetY - game.camera.y) * follow;
        }

        return {
            offsetX: game.cssWidth / 2 - game.camera.x * scale,
            offsetY: game.cssHeight / 2 - game.camera.y * scale
        };
    }

    function updateView(game, state) {
        const worldWidth = state.worldWidth || 1600;
        const worldHeight = state.worldHeight || 900;
        const coarse = document.documentElement.classList.contains("has-touch")
            || document.documentElement.classList.contains("telegram-mobile");
        // На сенсорных экранах приближаем кадр: обзор компенсирует камера.
        const scale = Math.min(game.cssWidth / worldWidth, game.cssHeight / worldHeight)
            * (coarse ? 1.18 : 1);
        const camera = updateCamera(game, worldWidth, worldHeight, scale);

        game.view = {
            worldWidth,
            worldHeight,
            scale,
            offsetX: camera.offsetX,
            offsetY: camera.offsetY
        };
    }

    function updatePointer(game, event) {
        const rect = game.canvas.getBoundingClientRect();
        const cssX = event.clientX - rect.left;
        const cssY = event.clientY - rect.top;

        game.mouse.worldX = (cssX - game.view.offsetX) / game.view.scale;
        game.mouse.worldY = (cssY - game.view.offsetY) / game.view.scale;
    }

    function findOwnEntity(state) {
        const planes = state.planes || [];
        const pilots = state.pilots || [];

        return planes.find((plane) => plane.slot === state.yourSlot && plane.alive)
            || planes.find((plane) => plane.slot === state.yourSlot)
            || pilots.find((pilot) => pilot.slot === state.yourSlot)
            || null;
    }

    function resolveAim(game) {
        const state = game.state;
        const touch = game.touch;

        // Правый стик задаёт направление прицела относительно своего аппарата.
        if (touch.aimActive && state) {
            const origin = findOwnEntity(state);

            if (origin) {
                const length = Math.hypot(touch.aimX, touch.aimY) || 1;

                return {
                    x: origin.x + (touch.aimX / length) * 700,
                    y: origin.y + (touch.aimY / length) * 700
                };
            }
        }

        if (game.mouse.aimed) {
            return { x: game.mouse.worldX, y: game.mouse.worldY };
        }

        // Без мыши и стика целимся по носу аппарата: так птеродактиль
        // не бросает копьё в случайную точку экрана.
        const ownPlane = state && (state.planes || []).find(
            (plane) => plane.slot === state.yourSlot && plane.alive);

        if (ownPlane) {
            const angle = ownPlane.angle || 0;

            return {
                x: ownPlane.x + Math.cos(angle) * 700,
                y: ownPlane.y + Math.sin(angle) * 700
            };
        }

        return { x: game.mouse.worldX, y: game.mouse.worldY };
    }

    function buildInput(game) {
        const keys = game.keys;
        const touch = game.touch;
        const right = keys.has("KeyD") || keys.has("ArrowRight") ? 1 : 0;
        const left = keys.has("KeyA") || keys.has("ArrowLeft") ? 1 : 0;
        const up = keys.has("KeyW") || keys.has("ArrowUp") ? 1 : 0;
        const down = keys.has("KeyS") || keys.has("ArrowDown") ? 1 : 0;
        const pad = window.myakGamepad?.isActive?.() ? window.myakGamepad.read() : null;
        const axes = pad ? pad.axes : [0, 0, 0, 0];
        const buttons = pad ? pad.buttons : [];
        const previous = game.gamepadButtons || [];
        const padDown = (index) => !!buttons[index] && !previous[index];
        const padTurn = axes[0] + (buttons[15] ? 1 : 0) - (buttons[14] ? 1 : 0);
        const padThrust = Math.max(0, -axes[1], buttons[0] ? 1 : 0, buttons[7] ? 1 : 0);
        const isPtero = isPterodactyl(game);
        const pteroFire = isPtero && !!buttons[11];

        if (pteroFire && game.state) {
            const plane = (game.state.planes || []).find(
                (item) => item.slot === game.state.yourSlot);

            if (plane) {
                game.touch.aimX = plane.x + axes[2] * 10;
                game.touch.aimY = plane.y + axes[3] * 10;
                game.touch.aimActive = true;
            }
        } else if (pad && isPtero) {
            game.touch.aimActive = false;
        }

        const ownPilot = game.state && (game.state.pilots || []).find(
            (item) => item.slot === game.state.yourSlot);
        const pilotInPlane = !ownPilot || ownPilot.state === "inplane";
        const contextPressed = padDown(3);
        const aim = resolveAim(game);

        game.gamepadPausePressed = padDown(9);

        let thrust = clamp((up - down) + touch.thrust - touch.moveY + padThrust, -1, 1);
        let turn = clamp((right - left) + touch.moveX + padTurn, -1, 1);

        // Современный биплан: 2D-стик задаёт курс, а газ включается автоматически.
        // Клавиатура и геймпад продолжают работать, когда стик не задействован.
        if (!isPtero
            && game.biplaneControl === "modern"
            && touch.moveActive
            && pilotInPlane) {
            const stickLength = Math.hypot(touch.moveX, touch.moveY);
            let desiredTurn = 0;

            if (stickLength > 0.15) {
                const state = game.state;
                const ownPlane = state && (state.planes || []).find(
                    (item) => item.slot === state.yourSlot);
                const targetAngle = Math.atan2(touch.moveY, touch.moveX);
                const currentAngle = ownPlane?.angle || 0;
                desiredTurn = clamp(
                    normalizeAngle(targetAngle - currentAngle) / 0.35,
                    -1,
                    1);
            }

            turn = desiredTurn;
            thrust = 1;
        }

        const input = {
            thrust,
            turn,
            moveX: clamp((right - left) + touch.moveX + padTurn, -1, 1),
            moveY: clamp((down - up) + touch.moveY + axes[1], -1, 1),
            aimX: aim.x,
            aimY: aim.y,
            fire: game.mouse.down
                || keys.has("KeyF")
                || touch.fire
                || (pteroFire || (!isPtero && (buttons[2] || buttons[7]))),
            ability: keys.has("Space") || game.abilityPressed || padDown(1) || padDown(5),
            reload: game.reloadPressed || padDown(4),
            eject: game.ejectPressed || (contextPressed && pilotInPlane),
            parachute: game.parachutePressed || (contextPressed && !pilotInPlane)
        };

        game.reloadPressed = false;
        game.ejectPressed = false;
        game.parachutePressed = false;
        game.abilityPressed = false;
        game.gamepadButtons = buttons.slice();
        return input;
    }

    async function frame(game, timestamp) {
        if (!game.running) {
            return;
        }

        const dt = game.lastTimestamp
            ? Math.max(0, Math.min(0.1, (timestamp - game.lastTimestamp) / 1000))
            : 0;
        game.lastTimestamp = timestamp;
        game.frameDelta = dt;

        const input = buildInput(game);

        if (game.gamepadPausePressed && !game.gamepadPauseHandled) {
            game.gamepadPauseHandled = true;
            game.dotNetRef.invokeMethodAsync("TogglePause");
        }

        if (!game.gamepadPausePressed) {
            game.gamepadPauseHandled = false;
        }

        let stateJson;

        try {
            stateJson = await game.dotNetRef.invokeMethodAsync("Tick", timestamp, input);
        } catch (error) {
            console.error("MyaKBiplane: Tick failed", error);
            game.running = false;
            return;
        }

        if (!game.running) {
            return;
        }

        updateParticles(game, dt);

        if (stateJson) {
            try {
                const state = JSON.parse(stateJson);

                if (state && state.worldWidth) {
                    game.state = state;

                    if (window.myakAudio) {
                        const own = (state.planes || []).find(
                            (item) => item.slot === state.yourSlot);

                        window.myakAudio.setCharge(own?.charge || 0);
                    }

                    updateTouchUi(game, state);
                    updateView(game, state);
                    handleEvents(game, state);
                    draw(game, state);
                }
            } catch (error) {
                console.error("MyaKBiplane: render state is invalid", error);
            }
        }

        game.rafId = window.requestAnimationFrame((nextTimestamp) => frame(game, nextTimestamp));
    }

    // Цвет привязан к стороне старта, а не к зрителю: слева всегда синий, справа красный.
    function slotColor(slot) {
        return slot === 0 ? activePalette.slot0 : activePalette.slot1;
    }

    function towerEyePoint(state) {
        const tower = state.tower || {};
        const base = tower.baseY || state.groundY || 876;
        const height = tower.height || 250;

        return {
            x: tower.x ?? 800,
            y: base - height + 25
        };
    }

    function isNoirPhase(phase) {
        return phase === "active";
    }

    function renderScene(game, state, colors, options) {
        const ctx = game.ctx;
        const view = game.view;
        const width = game.cssWidth;
        const height = game.cssHeight;
        activePalette = colors;

        const sky = ctx.createLinearGradient(0, 0, 0, height);
        sky.addColorStop(0, activePalette.skyTop);
        sky.addColorStop(0.55, activePalette.skyMiddle);
        sky.addColorStop(1, activePalette.skyBottom);
        ctx.fillStyle = sky;
        ctx.fillRect(0, 0, width, height);

        ctx.save();
        ctx.translate(view.offsetX, view.offsetY);
        ctx.scale(view.scale, view.scale);
        ctx.beginPath();
        ctx.rect(0, 0, view.worldWidth, view.worldHeight);
        ctx.clip();

        drawClouds(ctx, state.elapsed || 0, view);
        drawGround(ctx, state, view);
        drawWorldBorder(ctx, view);
        drawTower(ctx, state, view, options);

        for (const projectile of state.projectiles || []) {
            drawProjectile(ctx, projectile);
        }

        const planes = (state.planes || []).slice().sort((a, b) => {
            if (a.abandoned === b.abandoned) {
                return 0;
            }

            return a.abandoned ? -1 : 1;
        });

        for (const plane of planes) {
            if (!plane.alive) {
                continue;
            }

            ctx.save();

            if (plane.abandoned) {
                ctx.globalAlpha = 0.55;
            }

            ctx.translate(plane.x, plane.y);
            ctx.rotate(plane.angle);

            if (plane.kind === "pterodactyl") {
                drawPterodactyl(ctx, plane, state.elapsed || 0);
            } else {
                drawBiplane(ctx, plane, state.elapsed || 0);
            }

            ctx.restore();
            drawPlaneLabel(ctx, game, plane, state);
        }

        for (const pilot of state.pilots || []) {
            drawPilot(ctx, game, pilot, state);
        }

        drawParticles(ctx, game.particles);

        ctx.globalAlpha = 1;
        ctx.restore();
    }

    function draw(game, state) {
        const ctx = game.ctx;
        const view = game.view;
        const event = state.matchEvent;
        const phase = event?.phase;
        const eye = towerEyePoint(state);
        const options = { noir: isNoirPhase(phase), event, eye };

        if (phase === "transitionIn" || phase === "transitionOut") {
            const progress = clamp(event.progress ?? 0, 0, 1);
            const maxRadius = Math.hypot(view.worldWidth, view.worldHeight) * 1.15 * view.scale;
            // Цвета сходятся в глаз маяка при входе в нуар и расходятся из него
            // при возврате: заливка мира идёт по кругу вокруг глаза.
            const radius = phase === "transitionIn"
                ? maxRadius * (1 - progress)
                : maxRadius * progress;
            const eyeX = view.offsetX + (eye.x * view.scale);
            const eyeY = view.offsetY + (eye.y * view.scale);

            renderScene(game, state, getNoirPalette(), { ...options, noir: true });
            ctx.save();
            ctx.beginPath();
            ctx.arc(eyeX, eyeY, Math.max(0, radius), 0, Math.PI * 2);
            ctx.clip();
            renderScene(game, state, palette, { ...options, noir: false });
            ctx.restore();
        } else {
            renderScene(
                game,
                state,
                options.noir ? getNoirPalette() : palette,
                options);
        }

        drawEventOverlay(game, state, phase, event);
        activePalette = palette;
        drawOffscreenMarkers(game, state);
    }

    // Молнии и нуарная вуаль рисуются поверх мира в координатах экрана.
    function drawEventOverlay(game, state, phase, event) {
        const ctx = game.ctx;
        const view = game.view;

        if (!event) {
            return;
        }

        const lightning = event.lightning;

        if (lightning && (lightning.countdown > 0 || lightning.flash > 0)) {
            ctx.save();
            ctx.translate(view.offsetX, view.offsetY);
            ctx.scale(view.scale, view.scale);
            ctx.beginPath();
            ctx.rect(0, 0, view.worldWidth, view.worldHeight);
            ctx.clip();

            if (lightning.countdown > 0) {
                const urgency = clamp(1 - (lightning.countdown / 1.5), 0, 1);
                const pulse = 0.55 + (0.45 * Math.sin((state.elapsed || 0) * (10 + urgency * 18)));

                ctx.save();
                ctx.setLineDash([14, 10]);
                ctx.lineDashOffset = -(state.elapsed || 0) * 60;
                ctx.strokeStyle = `rgba(214, 238, 255, ${0.22 + (urgency * 0.3)})`;
                ctx.lineWidth = 2.5;
                ctx.shadowColor = "rgba(147, 197, 253, 0.8)";
                ctx.shadowBlur = 14;
                ctx.beginPath();
                ctx.moveTo(lightning.startX, lightning.startY);
                ctx.lineTo(lightning.endX, lightning.endY);
                ctx.stroke();
                ctx.setLineDash([]);

                // Мишень в точке будущего удара.
                ctx.strokeStyle = `rgba(226, 244, 255, ${0.4 + (pulse * 0.35)})`;
                ctx.lineWidth = 2;
                ctx.beginPath();
                ctx.arc(
                    lightning.endX,
                    lightning.endY,
                    10 + (urgency * 14) + (pulse * 4),
                    0,
                    Math.PI * 2);
                ctx.stroke();
                ctx.restore();
            }

            if (lightning.flash > 0) {
                const strength = clamp(lightning.flash / 0.3, 0, 1);
                const path = buildLightningPath(lightning);

                ctx.save();
                ctx.lineCap = "round";
                ctx.lineJoin = "round";
                ctx.shadowColor = "rgba(180, 225, 255, 0.95)";
                ctx.shadowBlur = 26 * strength;
                ctx.strokeStyle = `rgba(170, 220, 255, ${0.7 * strength})`;
                ctx.lineWidth = 12 * strength;
                strokeLightningPath(ctx, path);
                ctx.strokeStyle = `rgba(255, 255, 255, ${strength})`;
                ctx.lineWidth = 4 * strength;
                strokeLightningPath(ctx, path);
                ctx.restore();

                const glow = ctx.createRadialGradient(
                    lightning.endX,
                    lightning.endY,
                    0,
                    lightning.endX,
                    lightning.endY,
                    150 * strength);
                glow.addColorStop(0, `rgba(235, 248, 255, ${0.55 * strength})`);
                glow.addColorStop(1, "rgba(235, 248, 255, 0)");
                ctx.fillStyle = glow;
                ctx.beginPath();
                ctx.arc(lightning.endX, lightning.endY, 150 * strength, 0, Math.PI * 2);
                ctx.fill();
            }

            ctx.restore();

            if (lightning.flash > 0) {
                const strength = clamp(lightning.flash / 0.3, 0, 1);
                ctx.fillStyle = `rgba(230, 242, 255, ${strength * 0.16})`;
                ctx.fillRect(0, 0, game.cssWidth, game.cssHeight);
            }
        }

        if (phase === "active") {
            // Лёгкая вуаль по краям усиливает нуарную картинку.
            const vignette = ctx.createRadialGradient(
                game.cssWidth / 2,
                game.cssHeight / 2,
                Math.min(game.cssWidth, game.cssHeight) * 0.35,
                game.cssWidth / 2,
                game.cssHeight / 2,
                Math.max(game.cssWidth, game.cssHeight) * 0.75);
            vignette.addColorStop(0, "rgba(0, 0, 0, 0)");
            vignette.addColorStop(1, "rgba(0, 0, 0, 0.42)");
            ctx.fillStyle = vignette;
            ctx.fillRect(0, 0, game.cssWidth, game.cssHeight);
        }
    }

    function buildLightningPath(lightning) {
        const start = { x: lightning.startX, y: lightning.startY };
        const end = { x: lightning.endX, y: lightning.endY };
        const segments = 8;
        const points = [start];
        // Смещения детерминированы координатами удара, поэтому молния
        // не дрожит от кадра к кадру.
        let seed = Math.abs(Math.round((end.x * 73856093) ^ (end.y * 19349663))) || 1;

        const nextNoise = () => {
            seed = (seed * 1664525 + 1013904223) >>> 0;
            return (seed / 4294967296) - 0.5;
        };

        for (let i = 1; i < segments; i += 1) {
            const t = i / segments;
            const x = start.x + ((end.x - start.x) * t);
            const y = start.y + ((end.y - start.y) * t);
            const spread = Math.sin(t * Math.PI) * 26;
            points.push({
                x: x + (nextNoise() * spread * 2),
                y: y + (nextNoise() * spread * 0.6)
            });
        }

        points.push(end);
        return points;
    }

    function strokeLightningPath(ctx, points) {
        ctx.beginPath();
        ctx.moveTo(points[0].x, points[0].y);

        for (let i = 1; i < points.length; i += 1) {
            ctx.lineTo(points[i].x, points[i].y);
        }

        ctx.stroke();
    }

    // --- Маркеры целей за кадром -----------------------------------------

    // Собирает всё, на что стоит указать, когда оно ушло за край экрана.
    // Список расширяемый: сюда же попадут дроп-боксы и другие объекты.
    function collectOffscreenTargets(state) {
        const ownSlot = state.yourSlot;
        const targets = [];

        for (const plane of state.planes || []) {
            if (!plane.alive || plane.abandoned || plane.slot === ownSlot) {
                continue;
            }

            targets.push({
                icon: "skull",
                color: slotColor(plane.slot),
                x: plane.x,
                y: plane.y
            });
        }

        for (const pilot of state.pilots || []) {
            if (pilot.slot === ownSlot || pilot.state === "inplane") {
                continue;
            }

            targets.push({
                icon: "skull",
                color: slotColor(pilot.slot),
                x: pilot.x,
                y: pilot.y
            });
        }

        const tower = state.tower;

        if (tower && tower.width > 0) {
            targets.push({
                icon: "beacon",
                color: "#fbbf24",
                x: tower.x,
                y: tower.baseY - tower.height * 0.55
            });
        }

        // Дроп-боксы и другие будущие объекты добавляются сюда же:
        // { icon: "box", color: "#34d399", x, y }.

        return targets;
    }

    // Точка на рамке экрана по направлению от центра к цели.
    function projectToFrame(center, x, y, bounds) {
        const dx = x - center.x;
        const dy = y - center.y;
        const frameX = dx === 0
            ? Infinity
            : ((dx > 0 ? bounds.right : bounds.left) - center.x) / dx;
        const frameY = dy === 0
            ? Infinity
            : ((dy > 0 ? bounds.bottom : bounds.top) - center.y) / dy;
        const factor = Math.min(Math.abs(frameX), Math.abs(frameY), 1);

        return {
            x: clamp(center.x + dx * factor, bounds.left, bounds.right),
            y: clamp(center.y + dy * factor, bounds.top, bounds.bottom),
            angle: Math.atan2(dy, dx)
        };
    }

    function drawOffscreenMarkers(game, state) {
        const view = game.view;
        const width = game.cssWidth;
        const height = game.cssHeight;
        const coarse = document.documentElement.classList.contains("has-touch")
            || document.documentElement.classList.contains("telegram-mobile");
        const inset = coarse ? 30 : 18;
        const center = { x: width / 2, y: height / 2 };
        const bounds = {
            left: inset,
            right: width - inset,
            top: coarse ? 64 : 24,
            bottom: height - inset
        };

        if (bounds.right <= bounds.left || bounds.bottom <= bounds.top) {
            return;
        }

        for (const target of collectOffscreenTargets(state)) {
            const x = view.offsetX + target.x * view.scale;
            const y = view.offsetY + target.y * view.scale;

            if (x >= 0 && x <= width && y >= 0 && y <= height) {
                continue;
            }

            drawEdgeMarker(game.ctx, projectToFrame(center, x, y, bounds), target);
        }
    }

    function drawEdgeMarker(ctx, point, target) {
        const radius = 15;

        ctx.save();
        ctx.translate(point.x, point.y);

        ctx.beginPath();
        ctx.arc(0, 0, radius, 0, Math.PI * 2);
        ctx.fillStyle = "rgba(2, 6, 23, 0.72)";
        ctx.fill();
        ctx.lineWidth = 2;
        ctx.strokeStyle = target.color;
        ctx.stroke();

        drawEdgeIcon(ctx, target);

        // Указатель наружу: сразу видно, в какой стороне цель.
        ctx.rotate(point.angle);
        ctx.beginPath();
        ctx.moveTo(radius + 7, 0);
        ctx.lineTo(radius + 1, -5);
        ctx.lineTo(radius + 1, 5);
        ctx.closePath();
        ctx.fillStyle = target.color;
        ctx.fill();

        ctx.restore();
    }

    function drawEdgeIcon(ctx, target) {
        ctx.strokeStyle = target.color;
        ctx.fillStyle = target.color;
        ctx.lineWidth = 1.8;
        ctx.lineCap = "round";
        ctx.lineJoin = "round";

        if (target.icon === "beacon") {
            // Маяк: башня и огонёк сверху.
            ctx.beginPath();
            ctx.moveTo(-4.5, 6.5);
            ctx.lineTo(-1.5, -4);
            ctx.lineTo(1.5, -4);
            ctx.lineTo(4.5, 6.5);
            ctx.stroke();
            ctx.beginPath();
            ctx.moveTo(-2.5, 1.5);
            ctx.lineTo(2.5, 1.5);
            ctx.stroke();
            ctx.beginPath();
            ctx.arc(0, -7.5, 2.4, 0, Math.PI * 2);
            ctx.fill();
            return;
        }

        if (target.icon === "box") {
            ctx.strokeRect(-5.5, -4, 11, 9);
            ctx.beginPath();
            ctx.moveTo(-5.5, -1);
            ctx.lineTo(0, 2);
            ctx.lineTo(5.5, -1);
            ctx.stroke();
            return;
        }

        // Череп: силуэт цели в цвете её слота.
        ctx.beginPath();
        ctx.arc(0, -1.5, 6, Math.PI, 0);
        ctx.lineTo(5, 4);
        ctx.lineTo(-5, 4);
        ctx.closePath();
        ctx.fill();
        ctx.fillRect(-3.5, 4, 7, 2.4);
        ctx.fillStyle = "rgba(2, 6, 23, 0.92)";
        ctx.beginPath();
        ctx.arc(-2.2, -1, 1.5, 0, Math.PI * 2);
        ctx.fill();
        ctx.beginPath();
        ctx.arc(2.2, -1, 1.5, 0, Math.PI * 2);
        ctx.fill();
    }

    function drawClouds(ctx, elapsed, view) {
        const drift = elapsed * 5;

        for (const cloud of clouds) {
            const x = ((cloud.x + drift * cloud.speed) % (view.worldWidth + 240)) - 120;
            const y = cloud.y;

            ctx.globalAlpha = cloud.alpha;
            ctx.fillStyle = activePalette.cloud;
            ctx.beginPath();
            ctx.ellipse(x, y, cloud.radius, cloud.radius * 0.42, 0, 0, Math.PI * 2);
            ctx.ellipse(x + cloud.radius * 0.5, y - cloud.radius * 0.12, cloud.radius * 0.7, cloud.radius * 0.34, 0, 0, Math.PI * 2);
            ctx.ellipse(x - cloud.radius * 0.55, y + cloud.radius * 0.05, cloud.radius * 0.55, cloud.radius * 0.3, 0, 0, Math.PI * 2);
            ctx.fill();
        }

        ctx.globalAlpha = 1;
    }

    function drawGround(ctx, state, view) {
        const groundY = state.groundY || (view.worldHeight - 24);
        const groundHeight = Math.max(12, view.worldHeight - groundY);
        const grassHeight = Math.max(6, Math.min(12, groundHeight * 0.4));

        // Лес на горизонте — тёмно-зелёный силуэт, как в концепте.
        ctx.fillStyle = activePalette.treeLine;
        for (let x = -12; x < view.worldWidth + 24; x += 22) {
            const step = Math.floor((x + 12) / 22);
            const height = 24 + ((step * 7) % 18);

            ctx.beginPath();
            ctx.moveTo(x, groundY);
            ctx.lineTo(x + 11, groundY - height);
            ctx.lineTo(x + 22, groundY);
            ctx.closePath();
            ctx.fill();
        }

        const dirt = ctx.createLinearGradient(0, groundY, 0, view.worldHeight);
        dirt.addColorStop(0, activePalette.dirtTop);
        dirt.addColorStop(1, activePalette.dirtBottom);
        ctx.fillStyle = dirt;
        ctx.fillRect(0, groundY, view.worldWidth, groundHeight);

        ctx.fillStyle = activePalette.grass;
        ctx.fillRect(0, groundY, view.worldWidth, grassHeight);
        ctx.fillStyle = activePalette.grassLight;
        ctx.fillRect(0, groundY, view.worldWidth, 3);
        ctx.fillStyle = activePalette.grassDark;
        ctx.fillRect(0, groundY + grassHeight - 2, view.worldWidth, 2);

        // Травинки над кромкой.
        ctx.fillStyle = activePalette.grassLight;
        for (let x = 4; x < view.worldWidth; x += 18) {
            const height = 2 + (Math.floor(x / 18) % 3);
            ctx.fillRect(x, groundY - height, 2, height);
        }

        // Камешки в почве.
        ctx.fillStyle = activePalette.dirtSpeck;
        const speckZone = Math.max(1, groundHeight - grassHeight - 8);
        for (let x = 10; x < view.worldWidth; x += 34) {
            const y = groundY + grassHeight + 4 + (Math.floor(x / 34) * 13 % speckZone);
            ctx.fillRect(x, y, 3, 3);
        }
    }

    function drawWorldBorder(ctx, view) {
        ctx.lineWidth = 4;
        ctx.strokeStyle = "rgba(255, 255, 255, 0.16)";
        ctx.strokeRect(2, 2, view.worldWidth - 4, view.worldHeight - 4);

        ctx.lineWidth = 1;
        ctx.strokeStyle = "rgba(255, 255, 255, 0.05)";
        for (let x = 100; x < view.worldWidth; x += 100) {
            ctx.beginPath();
            ctx.moveTo(x, 0);
            ctx.lineTo(x, view.worldHeight);
            ctx.stroke();
        }

        for (let y = 100; y < view.worldHeight; y += 100) {
            ctx.beginPath();
            ctx.moveTo(0, y);
            ctx.lineTo(view.worldWidth, y);
            ctx.stroke();
        }
    }

    function towerShaftPath(ctx, cx, top, base, halfTop, halfBase) {
        ctx.beginPath();
        ctx.moveTo(cx - halfBase, base);
        ctx.lineTo(cx - halfTop, top);
        ctx.lineTo(cx + halfTop, top);
        ctx.lineTo(cx + halfBase, base);
        ctx.closePath();
    }

    function drawTowerShaft(ctx, cx, top, base, halfTop, halfBase) {
        // Левая и правая половины корпуса — два командных цвета.
        ctx.fillStyle = activePalette.towerLeft;
        ctx.beginPath();
        ctx.moveTo(cx - halfBase, base);
        ctx.lineTo(cx - halfTop, top);
        ctx.lineTo(cx, top);
        ctx.lineTo(cx, base);
        ctx.closePath();
        ctx.fill();

        ctx.fillStyle = activePalette.towerRight;
        ctx.beginPath();
        ctx.moveTo(cx + halfBase, base);
        ctx.lineTo(cx + halfTop, top);
        ctx.lineTo(cx, top);
        ctx.lineTo(cx, base);
        ctx.closePath();
        ctx.fill();

        ctx.save();
        towerShaftPath(ctx, cx, top, base, halfTop, halfBase);
        ctx.clip();

        // Узкие светлые грани по краям.
        ctx.fillStyle = activePalette.towerLeftLight;
        ctx.beginPath();
        ctx.moveTo(cx - halfBase + 2, base);
        ctx.lineTo(cx - halfTop + 2, top);
        ctx.lineTo(cx - halfTop + 5, top);
        ctx.lineTo(cx - halfBase + 6, base);
        ctx.closePath();
        ctx.fill();

        ctx.fillStyle = activePalette.towerRightLight;
        ctx.beginPath();
        ctx.moveTo(cx + halfBase - 2, base);
        ctx.lineTo(cx + halfTop - 2, top);
        ctx.lineTo(cx + halfTop - 5, top);
        ctx.lineTo(cx + halfBase - 6, base);
        ctx.closePath();
        ctx.fill();

        // Горизонтальные пояса обшивки.
        ctx.strokeStyle = "rgba(255, 255, 255, 0.18)";
        ctx.lineWidth = 1;

        for (let y = top + 24; y < base - 10; y += 30) {
            ctx.beginPath();
            ctx.moveTo(cx - halfBase, y);
            ctx.lineTo(cx + halfBase, y);
            ctx.stroke();
        }

        // Иллюминаторы: столбцы стоят на разной высоте, башня не симметрична.
        for (const [offset, start] of [[-8, top + 40], [8, top + 70]]) {
            for (let y = start; y < base - 50; y += 60) {
                ctx.fillStyle = activePalette.towerGlow;
                ctx.beginPath();
                ctx.arc(cx + offset, y, 2.8, 0, Math.PI * 2);
                ctx.fill();
                ctx.strokeStyle = "rgba(6, 22, 36, 0.55)";
                ctx.lineWidth = 1;
                ctx.stroke();
            }
        }

        // Арочная дверь у основания: тёмная рама с тёплым светом внутри.
        const doorTop = base - 30;

        ctx.fillStyle = activePalette.towerSteel;
        ctx.beginPath();
        ctx.moveTo(cx - 8, base);
        ctx.lineTo(cx - 8, doorTop + 7);
        ctx.quadraticCurveTo(cx, doorTop - 4, cx + 8, doorTop + 7);
        ctx.lineTo(cx + 8, base);
        ctx.closePath();
        ctx.fill();

        ctx.fillStyle = activePalette.towerGlow;
        ctx.beginPath();
        ctx.moveTo(cx - 6, base);
        ctx.lineTo(cx - 6, doorTop + 6);
        ctx.quadraticCurveTo(cx, doorTop - 2, cx + 6, doorTop + 6);
        ctx.lineTo(cx + 6, base);
        ctx.closePath();
        ctx.fill();
        ctx.strokeStyle = "rgba(6, 22, 36, 0.6)";
        ctx.lineWidth = 1.5;
        ctx.stroke();

        // Порог.
        ctx.fillStyle = activePalette.towerSteel;
        ctx.fillRect(cx - 9, base - 3, 18, 3);

        ctx.restore();

        // Шов между половинами и внешний контур.
        ctx.strokeStyle = "rgba(6, 22, 36, 0.3)";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(cx, top);
        ctx.lineTo(cx, base);
        ctx.stroke();

        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 2;
        towerShaftPath(ctx, cx, top, base, halfTop, halfBase);
        ctx.stroke();
    }

    function drawTowerGallery(ctx, cx, y) {
        const half = 23;
        const height = 8;

        // Плита галереи светлее купола: иначе балкон, фонарь и обод
        // сливаются в одно тёмное пятно.
        ctx.fillStyle = activePalette.towerSteelLight;
        pathRoundRect(ctx, cx - half, y, half * 2, height, 2);
        ctx.fill();
        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 2;
        ctx.stroke();

        ctx.fillStyle = "rgba(255, 255, 255, 0.4)";
        ctx.fillRect(cx - half + 2, y + 1, (half * 2) - 4, 2.5);

        // Кронштейны под плитой.
        ctx.fillStyle = activePalette.towerSteel;
        for (const offset of [-14, 0, 14]) {
            ctx.beginPath();
            ctx.moveTo(cx + offset - 3.5, y + height);
            ctx.lineTo(cx + offset + 3.5, y + height);
            ctx.lineTo(cx + offset, y + height + 6);
            ctx.closePath();
            ctx.fill();
            ctx.strokeStyle = activePalette.ink;
            ctx.lineWidth = 1;
            ctx.stroke();
        }
    }

    function drawTowerDome(ctx, cx, y, halfWidth) {
        const domeHeight = 20;

        ctx.fillStyle = activePalette.towerSteelLight;
        ctx.beginPath();
        ctx.moveTo(cx - halfWidth, y);
        ctx.quadraticCurveTo(cx - halfWidth, y - domeHeight, cx, y - domeHeight);
        ctx.quadraticCurveTo(cx + halfWidth, y - domeHeight, cx + halfWidth, y);
        ctx.closePath();
        ctx.fill();
        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 2;
        ctx.stroke();

        // Рёбра купола.
        ctx.strokeStyle = "rgba(255, 255, 255, 0.22)";
        ctx.lineWidth = 1;
        for (const rib of [-0.6, 0, 0.6]) {
            ctx.beginPath();
            ctx.moveTo(cx + (halfWidth * rib), y);
            ctx.quadraticCurveTo(
                cx + (halfWidth * rib * 1.3),
                y - (domeHeight * 0.75),
                cx + (halfWidth * rib * 0.2),
                y - domeHeight);
            ctx.stroke();
        }

        // Поясок на стыке с фонарём.
        ctx.fillStyle = activePalette.towerSteel;
        ctx.fillRect(cx - halfWidth - 1, y - 2.5, (halfWidth * 2) + 2, 5);
        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 1;
        ctx.strokeRect(cx - halfWidth - 1, y - 2.5, (halfWidth * 2) + 2, 5);

        // Шпиль с шариком.
        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.moveTo(cx, y - domeHeight);
        ctx.lineTo(cx, y - domeHeight - 11);
        ctx.stroke();

        ctx.fillStyle = activePalette.towerGlow;
        ctx.beginPath();
        ctx.arc(cx, y - domeHeight - 13, 2.6, 0, Math.PI * 2);
        ctx.fill();
        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 1;
        ctx.stroke();
    }

    function drawTowerEye(ctx, cx, cy, radius, pulse, elapsed, eyeMode = "color", heat = 0) {
        const awakeBands = [
            "#ff5a6e", "#ffd93d", "#7bdc7b",
            "#4dc9e6", "#8b6bff", "#ff6fd8"
        ];
        const asleepBands = [
            "#2c2c33", "#3e3e47", "#56565f",
            "#33333b", "#47474f", "#60606a"
        ];
        const isNoir = eyeMode === "noir";
        const bands = isNoir ? asleepBands : awakeBands;

        // Тёплое свечение изнутри фонаря. В нуаре глаз «нагревается»:
        // чем ближе конец события, тем жарче и тревожнее ореол.
        const glowAlpha = isNoir
            ? 0.12 + (heat * 0.55)
            : 0.5 + (pulse * 0.25);
        const glowRgb = isNoir ? "255, 110, 84" : "255, 235, 170";
        const glow = ctx.createRadialGradient(cx, cy, radius * 0.4, cx, cy, radius * 2.1);
        glow.addColorStop(0, `rgba(${glowRgb}, ${glowAlpha})`);
        glow.addColorStop(1, `rgba(${glowRgb}, 0)`);
        ctx.fillStyle = glow;
        ctx.beginPath();
        ctx.arc(cx, cy, radius * 2.1, 0, Math.PI * 2);
        ctx.fill();

        // Белок.
        ctx.fillStyle = isNoir ? "#b9b9c2" : "#f9feff";
        ctx.beginPath();
        ctx.arc(cx, cy, radius, 0, Math.PI * 2);
        ctx.fill();

        // Радужка: сектора медленно поворачиваются.
        const inner = radius * 0.30;
        const outer = radius * 0.86;
        const spin = (elapsed || 0) * (isNoir ? 0.12 : 0.35);
        const step = (Math.PI * 2) / bands.length;

        for (let i = 0; i < bands.length; i += 1) {
            const start = spin + (i * step);
            const end = start + step;

            ctx.beginPath();
            ctx.arc(cx, cy, outer, start, end);
            ctx.arc(cx, cy, inner, end, start, true);
            ctx.closePath();
            ctx.fillStyle = bands[i];
            ctx.fill();
        }

        // Тонкий ободок радужки отделяет её от белка.
        ctx.strokeStyle = "rgba(6, 22, 36, 0.4)";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.arc(cx, cy, outer, 0, Math.PI * 2);
        ctx.stroke();

        // Зрачок и блик.
        ctx.fillStyle = isNoir ? "#0d0d12" : "#161c2e";
        ctx.beginPath();
        ctx.arc(cx, cy, radius * (isNoir ? 0.48 : 0.42), 0, Math.PI * 2);
        ctx.fill();

        if (!isNoir) {
            ctx.fillStyle = "rgba(255, 255, 255, 0.92)";
            ctx.beginPath();
            ctx.arc(cx - (radius * 0.3), cy - (radius * 0.34), radius * 0.13, 0, Math.PI * 2);
            ctx.fill();
        }

        // Сонное веко: в нуаре глаз прикрыт, но по мере нагрева
        // веко подрагивает и приподнимается, открывая зрачок.
        if (isNoir) {
            const twitch = 0.08 * Math.sin((elapsed || 0) * (2.5 + heat * 9));
            const openness = clamp(0.18 + (heat * 0.5) + twitch, 0.05, 0.78);
            const lidY = (cy - radius) + ((1 - openness) * radius * 2);

            ctx.save();
            ctx.beginPath();
            ctx.arc(cx, cy, radius + 0.5, 0, Math.PI * 2);
            ctx.clip();
            ctx.fillStyle = "#13131a";
            ctx.beginPath();
            ctx.moveTo(cx - radius - 1, cy - radius - 1);
            ctx.lineTo(cx + radius + 1, cy - radius - 1);
            ctx.lineTo(cx + radius + 1, lidY);
            ctx.quadraticCurveTo(cx, lidY + (radius * 0.28), cx - radius - 1, lidY);
            ctx.closePath();
            ctx.fill();
            ctx.strokeStyle = "rgba(160, 160, 172, 0.55)";
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.moveTo(cx - radius, lidY);
            ctx.quadraticCurveTo(cx, lidY + (radius * 0.28), cx + radius, lidY);
            ctx.stroke();
            ctx.restore();
        }

        ctx.strokeStyle = isNoir ? "rgba(8, 8, 14, 0.9)" : "rgba(10, 28, 44, 0.8)";
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.arc(cx, cy, radius, 0, Math.PI * 2);
        ctx.stroke();
    }

    function drawTowerLantern(ctx, cx, y, pulse, elapsed, eyeMode = "color", heat = 0) {
        const half = 14;
        const bodyHeight = 34;

        // Стекло фонаря.
        ctx.fillStyle = activePalette.noir ? "rgba(120, 120, 136, 0.42)" : "rgba(214, 243, 255, 0.5)";
        ctx.fillRect(cx - half, y, half * 2, bodyHeight);

        // Глаз и его свечение не должны вылезать за стекло и заливать
        // стойки каркаса, поэтому рисуем их внутри клипа.
        ctx.save();
        ctx.beginPath();
        ctx.rect(cx - half + 1, y + 1, (half * 2) - 2, bodyHeight - 2);
        ctx.clip();
        drawTowerEye(ctx, cx, y + (bodyHeight / 2), 9.5, pulse, elapsed, eyeMode, heat);
        ctx.restore();

        // Каркас.
        ctx.strokeStyle = activePalette.towerSteel;
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.moveTo(cx - half, y);
        ctx.lineTo(cx - half, y + bodyHeight);
        ctx.moveTo(cx + half, y);
        ctx.lineTo(cx + half, y + bodyHeight);
        ctx.stroke();

        // Угловые стойки на стекле — фонарь читается как витраж.
        ctx.strokeStyle = "rgba(38, 64, 90, 0.55)";
        ctx.lineWidth = 1.2;
        ctx.beginPath();
        ctx.moveTo(cx - 4, y + 1);
        ctx.lineTo(cx - 4, y + bodyHeight - 1);
        ctx.moveTo(cx + 4, y + 1);
        ctx.lineTo(cx + 4, y + bodyHeight - 1);
        ctx.stroke();

        ctx.strokeStyle = activePalette.towerSteel;
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.moveTo(cx - half, y + bodyHeight - 1.5);
        ctx.lineTo(cx + half, y + bodyHeight - 1.5);
        ctx.stroke();
    }

    function drawTowerBeam(ctx, cx, cy, direction, length, alpha) {
        const spread = 26;

        // Мягкий градиент по длине луча: без него конец обрывается
        // прямоугольной «планкой».
        const beam = ctx.createLinearGradient(cx, cy, cx + (direction * length), cy);
        beam.addColorStop(0, `rgba(242, 253, 255, ${alpha})`);
        beam.addColorStop(0.5, `rgba(242, 253, 255, ${alpha * 0.5})`);
        beam.addColorStop(1, "rgba(242, 253, 255, 0)");

        ctx.fillStyle = beam;
        ctx.beginPath();
        ctx.moveTo(cx, cy - 3);
        ctx.lineTo(cx + (direction * length), cy - spread);
        ctx.lineTo(cx + (direction * length), cy + spread);
        ctx.lineTo(cx, cy + 3);
        ctx.closePath();
        ctx.fill();
    }

    function drawTower(ctx, state, view, options) {
        const tower = state.tower;

        if (!tower) {
            return;
        }

        const event = options?.event;
        const noirScene = !!options?.noir;
        let eyeMode = noirScene ? "noir" : "color";
        let warning = 0;
        let heat = 0;

        if (event) {
            warning = event.warning || 0;
            heat = event.eyeHeat || 0;

            if (warning > 0 && (event.phase === "scheduled" || event.phase === "active")) {
                // Чем ближе смена цветов, тем чаще глаз мигает между
                // цветной и нуарной версиями.
                const frequency = 1.5 + (warning * 6.5);
                const elapsedNow = state.elapsed || 0;
                const blinkOn = Math.sin(elapsedNow * frequency * Math.PI * 2) > 0;

                if (blinkOn) {
                    eyeMode = noirScene ? "color" : "noir";
                }
            }
        }

        const cx = tower.x;
        const base = tower.baseY || state.groundY || (view.worldHeight - 24);
        const height = tower.height || 250;
        const width = tower.width || 48;
        const top = base - height;
        const elapsed = state.elapsed || 0;
        const pulse = 0.55 + (0.45 * Math.sin(elapsed * 2.6));
        const halfTop = width * 0.30;
        const halfBase = width * 0.5;
        const shaftTop = top + 48;
        const shaftBase = base - 16;

        ctx.save();

        // Лучи из фонаря — позади башни, чтобы не закрывать корпус.
        const sweep = Math.sin(elapsed * 0.9);
        drawTowerBeam(ctx, cx, top + 26, -1, 150 + (sweep * 40), 0.09);
        drawTowerBeam(ctx, cx, top + 26, 1, 150 - (sweep * 40), 0.09);

        // Каменный цоколь: две ступени с расшивкой швов.
        ctx.fillStyle = activePalette.towerBase;
        ctx.fillRect(cx - halfBase - 10, base - 8, (halfBase * 2) + 20, 8);
        ctx.strokeStyle = activePalette.ink;
        ctx.lineWidth = 2;
        ctx.strokeRect(cx - halfBase - 10, base - 8, (halfBase * 2) + 20, 8);

        ctx.fillStyle = "#f7fdff";
        ctx.fillRect(cx - halfBase - 4, base - 16, (halfBase * 2) + 8, 8);
        ctx.strokeRect(cx - halfBase - 4, base - 16, (halfBase * 2) + 8, 8);

        // Расшивка камня и тень у подножия: иначе ступени выглядят
        // пластиковым пьедесталом.
        ctx.strokeStyle = "rgba(38, 64, 90, 0.3)";
        ctx.lineWidth = 1;

        for (const sx of [-28, -10, 10, 28]) {
            ctx.beginPath();
            ctx.moveTo(cx + sx, base - 8);
            ctx.lineTo(cx + sx + 2, base);
            ctx.stroke();
        }

        ctx.fillStyle = "rgba(38, 64, 90, 0.2)";
        ctx.fillRect(cx - halfBase - 10, base - 3, (halfBase * 2) + 20, 3);

        drawTowerShaft(ctx, cx, shaftTop, shaftBase, halfTop, halfBase);
        drawTowerGallery(ctx, cx, top + 41);
        drawTowerLantern(ctx, cx, top + 8, pulse, elapsed, eyeMode, heat);
        drawTowerDome(ctx, cx, top + 8, 16);

        ctx.font = "700 11px 'Segoe UI', sans-serif";
        ctx.textAlign = "center";
        ctx.lineWidth = 3;
        ctx.strokeStyle = "rgba(6, 26, 40, 0.65)";
        ctx.strokeText(t("МАЯК"), cx, top - 38);
        ctx.fillStyle = "#f4fcff";
        ctx.fillText(t("МАЯК"), cx, top - 38);

        // Счёт матча — прямо на башне, ниже фонаря: у верхней трети он
        // сливался с галереей в одно тёмное пятно. В обучении счёт отключён.
        if (!state.training) {
            drawTowerScore(ctx, state, cx, top + (height * 0.56));
        }

        ctx.restore();
    }

    function drawTowerScore(ctx, state, cx, y) {
        const scores = state.scores || [0, 0];
        const yourSlot = state.yourSlot || 0;
        const yourScore = scores[yourSlot] || 0;
        const opponentScore = scores[1 - yourSlot] || 0;
        const opponentIsBot = (state.planes || []).some((plane) => plane.slot !== yourSlot && plane.isBot);
        const caption = opponentIsBot ? t("ВЫ · БОТ") : t("ВЫ · СОПЕРНИК");

        ctx.save();
        ctx.textAlign = "left";
        ctx.textBaseline = "middle";

        ctx.font = "700 9px 'Segoe UI', sans-serif";
        const captionWidth = ctx.measureText(caption).width;

        ctx.font = "700 22px 'Segoe UI', sans-serif";
        const yourText = String(yourScore);
        const separator = " : ";
        const opponentText = String(opponentScore);
        const yourWidth = ctx.measureText(yourText).width;
        const separatorWidth = ctx.measureText(separator).width;
        const opponentWidth = ctx.measureText(opponentText).width;
        const scoreWidth = yourWidth + separatorWidth + opponentWidth;

        const plaqueWidth = Math.max(64, scoreWidth + 22, captionWidth + 14);
        const plaqueHeight = 46;
        const left = cx - plaqueWidth / 2;
        const top = y - plaqueHeight / 2;

        ctx.fillStyle = "rgba(6, 22, 36, 0.78)";
        pathRoundRect(ctx, left, top, plaqueWidth, plaqueHeight, 8);
        ctx.fill();
        ctx.strokeStyle = "rgba(255, 255, 255, 0.35)";
        ctx.lineWidth = 1;
        ctx.stroke();

        ctx.textAlign = "center";
        ctx.font = "700 9px 'Segoe UI', sans-serif";
        ctx.fillStyle = "rgba(214, 240, 250, 0.85)";
        ctx.fillText(caption, cx, top + 11);

        ctx.textAlign = "left";
        ctx.font = "700 22px 'Segoe UI', sans-serif";
        let x = cx - scoreWidth / 2;

        // Цвета счёта тоже привязаны к стороне: левая синяя, правая красная.
        ctx.fillStyle = yourSlot === 0 ? "#8fe0ff" : "#ffb3ad";
        ctx.fillText(yourText, x, top + 32);
        x += yourWidth;

        ctx.fillStyle = "rgba(214, 240, 250, 0.7)";
        ctx.fillText(separator, x, top + 32);
        x += separatorWidth;

        ctx.fillStyle = yourSlot === 0 ? "#ffb3ad" : "#8fe0ff";
        ctx.fillText(opponentText, x, top + 32);

        ctx.restore();
    }

    function drawProjectile(ctx, projectile) {
        const color = slotColor(projectile.slot);

        ctx.save();
        ctx.translate(projectile.x, projectile.y);
        ctx.rotate(projectile.angle);
        ctx.shadowColor = color;
        ctx.shadowBlur = 10;

        if (projectile.kind === "spear") {
            const length = projectile.length || 40;
            ctx.lineCap = "round";
            ctx.lineWidth = 3;
            ctx.strokeStyle = color;
            ctx.beginPath();
            ctx.moveTo(-length / 2, 0);
            ctx.lineTo(length / 2, 0);
            ctx.stroke();

            ctx.fillStyle = "#f8fafc";
            ctx.beginPath();
            ctx.moveTo(length / 2 + 7, 0);
            ctx.lineTo(length / 2 - 3, -5);
            ctx.lineTo(length / 2 - 3, 5);
            ctx.closePath();
            ctx.fill();
        } else {
            const radius = Math.max(1.5, projectile.radius || 4.5);
            ctx.fillStyle = color;
            ctx.beginPath();
            ctx.arc(0, 0, radius, 0, Math.PI * 2);
            ctx.fill();
        }

        ctx.restore();
    }

    // Цвет команды приходит из настроек комнаты. Из него выводятся вторичные
    // тона аппарата и лётчика, поэтому отдельного скина на каждый цвет не нужно.
    const teamColorTools = window.myakTeamColors;
    const defaultTeamColors = teamColorTools.defaultPresets;

    let teamSkins = {
        0: { hide: "#7dd3fc", accent: "#e2e8f0" },
        1: { hide: "#f7a3a0", accent: "#fee2e2" }
    };

    // Модели нарисованы в своих единицах (~80 длиной) и вписаны в хитбокс.
    const planeModelScale = 0.66;

    function applyTeamColors(colors) {
        const host = colors[0];
        const guest = colors[1];

        palette.slot0 = host;
        palette.slot1 = guest;
        palette.towerLeft = host;
        palette.towerRight = guest;
        palette.towerLeftLight = teamColorTools.lift(host, 0.3);
        palette.towerRightLight = teamColorTools.lift(guest, 0.3);
        noirPalette = null;

        teamSkins = {
            0: teamColorTools.tones(host),
            1: teamColorTools.tones(guest)
        };
    }

    function configureTeamColors(hostColor, presets) {
        const pair = teamColorTools.configure(hostColor, presets);

        applyTeamColors([pair.host, pair.guest]);
        return [pair.host, pair.guest];
    }

    applyTeamColors(defaultTeamColors);

    function planePalette(slot, hitFlash) {
        if (hitFlash > 0) {
            return {
                body: "#ffffff",
                hide: "#ffffff",
                accent: "#ffffff",
                ink: "rgba(4, 18, 31, 0.45)"
            };
        }

        const skin = teamSkins[slot] || teamSkins[0];
        return {
            body: slotColor(slot),
            hide: skin.hide,
            accent: skin.accent,
            ink: "rgba(4, 18, 31, 0.82)"
        };
    }

    // Палитра лётчика: контур непрозрачный, иначе пиксельный спрайт «сереет».
    function pilotPalette(slot) {
        const skin = teamSkins[slot] || teamSkins[0];
        return {
            body: slotColor(slot),
            hide: skin.hide,
            accent: skin.accent,
            ink: teamColorTools.darken(slotColor(slot), 0.72)
        };
    }

    // Биплан в профиль, три четверти: нос справа, кабина на спине,
    // крылья идут диагонально. Кабина сдвинута к хвосту, поэтому
    // читается сторона катапультирования.
    function drawBiplaneModel(ctx, p, elapsed, abandoned) {
        ctx.lineWidth = 2;
        ctx.lineJoin = "round";
        ctx.lineCap = "round";

        // Хвостовой стабилизатор.
        ctx.fillStyle = p.hide;
        ctx.strokeStyle = p.ink;
        ctx.beginPath();
        ctx.moveTo(-43, -1.5);
        ctx.lineTo(-24, -3.5);
        ctx.lineTo(-24, 0.5);
        ctx.lineTo(-43, 3);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Киль.
        ctx.fillStyle = p.body;
        ctx.beginPath();
        ctx.moveTo(-41, -2);
        ctx.lineTo(-38, -18);
        ctx.quadraticCurveTo(-32, -13, -28, -3);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Нижнее крыло.
        ctx.beginPath();
        ctx.moveTo(-19, 7);
        ctx.lineTo(14, 8);
        ctx.quadraticCurveTo(18, 8.4, 18, 11);
        ctx.quadraticCurveTo(18, 14, 14, 14.6);
        ctx.lineTo(-19, 13.4);
        ctx.quadraticCurveTo(-22, 13, -22, 10.4);
        ctx.quadraticCurveTo(-22, 8, -19, 7);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Верхнее крыло: сдвинуто вперёд и приподнято.
        ctx.beginPath();
        ctx.moveTo(-16, -21);
        ctx.lineTo(15, -19);
        ctx.quadraticCurveTo(19, -18.5, 19, -16);
        ctx.quadraticCurveTo(19, -13.5, 15, -13);
        ctx.lineTo(-16, -15);
        ctx.quadraticCurveTo(-19, -15.5, -19, -18);
        ctx.quadraticCurveTo(-19, -20.5, -16, -21);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Светлая нижняя кромка верхнего крыла.
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.moveTo(-15, -15.6);
        ctx.lineTo(14, -13.6);
        ctx.stroke();

        // Межкрыльевые стойки у законцовок.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.6;
        ctx.beginPath();
        ctx.moveTo(16, -13.4);
        ctx.lineTo(17, 12.6);
        ctx.moveTo(-17, -15.2);
        ctx.lineTo(-19, 12);
        ctx.stroke();

        // Кабанные стойки от фюзеляжа к верхнему крылу.
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.moveTo(-6, -6);
        ctx.lineTo(-6, -15);
        ctx.moveTo(5, -6.6);
        ctx.lineTo(5, -13.6);
        ctx.stroke();

        // Фюзеляж.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 2;
        ctx.fillStyle = p.body;
        ctx.beginPath();
        ctx.moveTo(26, -4);
        ctx.bezierCurveTo(20, -7, 12, -7.4, 2, -7);
        ctx.bezierCurveTo(-10, -6.4, -26, -6, -40, -3);
        ctx.lineTo(-40, 1);
        ctx.bezierCurveTo(-28, 3, -12, 4.8, 2, 5);
        ctx.bezierCurveTo(12, 5.2, 22, 5, 26, 3);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Светлое брюхо.
        ctx.beginPath();
        ctx.moveTo(-38, 0.7);
        ctx.bezierCurveTo(-26, 2.8, -10, 4.5, 2, 4.7);
        ctx.bezierCurveTo(12, 4.9, 22, 4.6, 25, 2.6);
        ctx.bezierCurveTo(20, 4, 10, 4.2, 2, 3.9);
        ctx.bezierCurveTo(-10, 3.4, -26, 2, -38, 0.7);
        ctx.closePath();
        ctx.fillStyle = p.hide;
        ctx.fill();

        // Капот двигателя.
        ctx.fillStyle = p.body;
        ctx.strokeStyle = p.ink;
        ctx.beginPath();
        ctx.ellipse(26, -0.5, 6.4, 7, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        // Передняя кромка капота.
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.6;
        ctx.beginPath();
        ctx.ellipse(28, -0.5, 3.2, 6.2, 0, -Math.PI / 2, Math.PI / 2);
        ctx.stroke();

        // Кабина: открытый проём на спине.
        ctx.fillStyle = p.ink;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(4, -6.4, 9, 3.4, 0, 0, Math.PI * 2);
        ctx.fill();

        // Козырёк кабины.
        ctx.fillStyle = "rgba(226, 232, 240, 0.8)";
        ctx.beginPath();
        ctx.moveTo(12.4, -7.2);
        ctx.lineTo(15, -14);
        ctx.lineTo(13.4, -7);
        ctx.closePath();
        ctx.fill();

        // Лётчик в профиль. В бесхозном аппарате кабина пустая.
        if (!abandoned) {
            // Шарф.
            ctx.strokeStyle = p.accent;
            ctx.lineWidth = 1.8;
            ctx.beginPath();
            ctx.moveTo(3, -7);
            ctx.quadraticCurveTo(-5, -8.4, -13, -7.2);
            ctx.stroke();

            // Плечи и спина.
            ctx.fillStyle = p.body;
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 1.3;
            ctx.beginPath();
            ctx.moveTo(0, -5.6);
            ctx.lineTo(-0.6, -9.4);
            ctx.quadraticCurveTo(3, -10.6, 6.6, -9.4);
            ctx.lineTo(7, -5.4);
            ctx.closePath();
            ctx.fill();
            ctx.stroke();

            // Голова.
            ctx.fillStyle = p.accent;
            ctx.beginPath();
            ctx.arc(3.4, -10.8, 3, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();

            // Шлем.
            ctx.fillStyle = p.body;
            ctx.beginPath();
            ctx.arc(3.4, -10.8, 3.3, Math.PI * 1.02, Math.PI * 1.98);
            ctx.closePath();
            ctx.fill();
            ctx.stroke();

            // Очки.
            ctx.fillStyle = p.ink;
            ctx.beginPath();
            ctx.ellipse(5.6, -10.8, 1.5, 1.05, 0, 0, Math.PI * 2);
            ctx.fill();
        }

        // Шасси: стойка и колесо.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.moveTo(6, 5);
        ctx.lineTo(8, 14);
        ctx.stroke();
        ctx.fillStyle = p.ink;
        ctx.beginPath();
        ctx.arc(8, 16.4, 3.6, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = p.hide;
        ctx.beginPath();
        ctx.arc(8, 16.4, 1.4, 0, Math.PI * 2);
        ctx.fill();

        // Винт сбоку — узкий вращающийся эллипс.
        const a = elapsed * Math.PI * 2 * 4;
        const spinX = Math.sin(a) * 2.6;
        const spinY = Math.cos(a) * 12;
        ctx.strokeStyle = p.accent;
        ctx.lineWidth = 2.8;
        ctx.beginPath();
        ctx.moveTo(33 + spinX, -spinY - 0.5);
        ctx.lineTo(33 - spinX, spinY - 0.5);
        ctx.stroke();

        // Кок винта.
        ctx.fillStyle = p.ink;
        ctx.beginPath();
        ctx.arc(33, -0.5, 2, 0, Math.PI * 2);
        ctx.fill();
    }

    // Птеродактиль: мембранные крылья, тонкое тело, наездник на загривке.
    // Крылья машут, поэтому модель остаётся анимированной, а не маской.
    function drawPterodactylModel(ctx, p, elapsed, abandoned) {
        const beat = Math.sin(elapsed * Math.PI * 2 * 2.5);
        const flap = beat;

        ctx.lineJoin = "round";
        ctx.lineCap = "round";
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.8;

        // Дальнее крыло: от плеча назад и вверх, короче переднего.
        ctx.save();
        ctx.translate(2, -6);
        ctx.rotate(-0.12 - flap * 0.18);
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.bezierCurveTo(-6, -9, -16, -20, -26, -27);
        ctx.bezierCurveTo(-24, -17, -19, -10, -13, -5);
        ctx.bezierCurveTo(-8, -3, -4, -1, 0, 0);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.stroke();

        // Кость переднего края и рёбра мембраны.
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.6;
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.bezierCurveTo(-6, -9, -16, -20, -26, -27);
        ctx.stroke();
        ctx.globalAlpha = 0.35;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 0.8;
        ctx.beginPath();
        ctx.moveTo(-2, -1);
        ctx.lineTo(-15, -12);
        ctx.moveTo(-3, -2);
        ctx.lineTo(-10, -6);
        ctx.stroke();
        ctx.globalAlpha = 1;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.8;
        ctx.restore();

        // Хвост с ромбовидной лопастью.
        ctx.beginPath();
        ctx.moveTo(-22, 1);
        ctx.lineTo(-38, -2);
        ctx.stroke();
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.1;
        ctx.stroke();
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.2;
        ctx.beginPath();
        ctx.moveTo(-45, -3);
        ctx.lineTo(-42, -7);
        ctx.lineTo(-39, -3);
        ctx.lineTo(-42, 1);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.stroke();
        ctx.lineWidth = 1.8;

        // Тело: спина командным цветом, брюхо светлым.
        ctx.beginPath();
        ctx.moveTo(-24, 0);
        ctx.bezierCurveTo(-20, -5, -6, -8, 8, -6);
        ctx.bezierCurveTo(14, -5, 17, -3, 18, 0);
        ctx.lineTo(17, 3);
        ctx.bezierCurveTo(12, 6, 0, 8, -10, 6);
        ctx.bezierCurveTo(-20, 5, -24, 2, -24, 0);
        ctx.closePath();
        ctx.fillStyle = p.hide;
        ctx.fill();
        ctx.stroke();

        ctx.beginPath();
        ctx.moveTo(-24, 0);
        ctx.bezierCurveTo(-20, -5, -6, -8, 8, -6);
        ctx.bezierCurveTo(14, -5, 17, -3, 18, 0);
        ctx.lineTo(4, 1);
        ctx.bezierCurveTo(-8, 0, -18, 1, -24, 0);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();

        // Задние лапы.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.8;
        ctx.beginPath();
        ctx.moveTo(-6, 6);
        ctx.quadraticCurveTo(-11, 9, -15, 9);
        ctx.moveTo(-2, 7);
        ctx.quadraticCurveTo(-6, 10, -10, 10);
        ctx.stroke();
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 0.9;
        ctx.stroke();
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.8;

        // Шея: короткая и тонкая, начинается внутри груди.
        ctx.lineWidth = 6;
        ctx.beginPath();
        ctx.moveTo(14, -2);
        ctx.quadraticCurveTo(17, -7, 21, -9);
        ctx.stroke();
        ctx.strokeStyle = p.body;
        ctx.lineWidth = 3.6;
        ctx.stroke();
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.8;

        // Череп.
        ctx.beginPath();
        ctx.moveTo(16, -12);
        ctx.bezierCurveTo(18, -15, 24, -15, 26, -11);
        ctx.lineTo(25, -6);
        ctx.bezierCurveTo(21, -6, 17, -8, 16, -12);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.stroke();

        // Гребень.
        ctx.beginPath();
        ctx.moveTo(18, -13);
        ctx.lineTo(11, -21);
        ctx.lineTo(25, -13);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.stroke();

        // Клюв: кость, длинный и узкий.
        ctx.beginPath();
        ctx.moveTo(22, -12);
        ctx.lineTo(41, -7);
        ctx.lineTo(24, -7);
        ctx.closePath();
        ctx.fillStyle = p.accent;
        ctx.fill();
        ctx.stroke();

        // Рот.
        ctx.lineWidth = 0.8;
        ctx.beginPath();
        ctx.moveTo(25, -9);
        ctx.lineTo(36, -8);
        ctx.stroke();
        ctx.lineWidth = 1.8;

        // Глаз.
        ctx.fillStyle = p.ink;
        ctx.beginPath();
        ctx.arc(19, -11, 1.1, 0, Math.PI * 2);
        ctx.fill();

        // Переднее крыло: вперёд и вниз, длиннее заднего.
        ctx.save();
        ctx.translate(10, 1);
        ctx.rotate(0.14 + flap * 0.16);
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.bezierCurveTo(9, 7, 19, 13, 29, 16);
        ctx.bezierCurveTo(25, 9, 19, 5, 13, 4);
        ctx.bezierCurveTo(8, 3, 3, 1, 0, 0);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.stroke();

        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.6;
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.bezierCurveTo(9, 7, 19, 13, 29, 16);
        ctx.stroke();

        ctx.globalAlpha = 0.35;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 0.8;
        ctx.beginPath();
        ctx.moveTo(1, 0);
        ctx.lineTo(16, 5);
        ctx.moveTo(1, 1);
        ctx.lineTo(9, 3);
        ctx.stroke();
        ctx.globalAlpha = 1;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.8;
        ctx.restore();

        // Наездник-неандерталец: покачивается в такт крыльям, нога болтается,
        // рука с копьём делает короткий выпад. В бесхозной машине его нет.
        ctx.save();
        const riderPush = Math.sin(elapsed * Math.PI * 2 * 2.5 + 0.8) * 1.4;
        const riderBob = beat * 0.9;
        ctx.translate(-8, -8 + riderBob);
        ctx.rotate(beat * 0.05);

        if (!abandoned) {
            // Нога по флангу — болтается в такт.
            ctx.save();
            ctx.rotate(Math.sin(elapsed * Math.PI * 2 * 2.5 + 1.2) * 0.12);
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 2.6;
            ctx.beginPath();
            ctx.moveTo(0, 0);
            ctx.lineTo(4, 3);
            ctx.lineTo(2, 7);
            ctx.stroke();
            ctx.strokeStyle = p.hide;
            ctx.lineWidth = 1.3;
            ctx.stroke();
            ctx.restore();

            // Торс с наклоном вперёд.
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 1.2;
            ctx.fillStyle = p.accent;
            ctx.beginPath();
            ctx.moveTo(-4, 0);
            ctx.lineTo(-5, -6);
            ctx.quadraticCurveTo(-1, -9, 2, -6);
            ctx.lineTo(3, 0);
            ctx.quadraticCurveTo(0, 2, -4, 0);
            ctx.closePath();
            ctx.fill();
            ctx.stroke();

            // Набедренная повязка — командный цвет.
            ctx.beginPath();
            ctx.moveTo(-4, -1);
            ctx.lineTo(3, -3);
            ctx.lineTo(3, 0);
            ctx.lineTo(-3, 2);
            ctx.closePath();
            ctx.fillStyle = p.body;
            ctx.fill();
            ctx.stroke();

            // Рука к древку — выпад на каждый взмах.
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 2.4;
            ctx.beginPath();
            ctx.moveTo(2, -6);
            ctx.lineTo(8 + riderPush, -13);
            ctx.stroke();
            ctx.strokeStyle = p.accent;
            ctx.lineWidth = 1.2;
            ctx.stroke();

            // Голова.
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 1.2;
            ctx.fillStyle = p.accent;
            ctx.beginPath();
            ctx.arc(0, -11, 3.4, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();

            // Волосы.
            ctx.fillStyle = p.ink;
            ctx.beginPath();
            ctx.arc(0, -12, 3.5, Math.PI * 0.95, Math.PI * 1.95);
            ctx.closePath();
            ctx.fill();

            // Борода.
            ctx.beginPath();
            ctx.moveTo(2, -8);
            ctx.lineTo(3, -4);
            ctx.lineTo(0, -6);
            ctx.closePath();
            ctx.fill();

            // Копьё над головой, наконечник впереди.
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 2.4;
            ctx.beginPath();
            ctx.moveTo(-8 + riderPush, -14);
            ctx.lineTo(26 + riderPush, -15);
            ctx.stroke();
            ctx.strokeStyle = p.hide;
            ctx.lineWidth = 1.2;
            ctx.stroke();

            ctx.beginPath();
            ctx.moveTo(25 + riderPush, -14);
            ctx.lineTo(33 + riderPush, -16);
            ctx.lineTo(27 + riderPush, -11);
            ctx.closePath();
            ctx.fillStyle = p.accent;
            ctx.fill();
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 1;
            ctx.stroke();
        }

        ctx.restore();
    }

    function drawBiplane(ctx, plane, elapsed) {
        const state = plane.abandoned ? "abandoned" : "flying";
        const drawn = window.myakAtlas?.draw(ctx, "biplane", state, elapsed, {
            slot: plane.slot,
            palette: planePalette(plane.slot, 0),
            scale: planeModelScale,
            flash: plane.hitFlash > 0,
            instance: plane,
            key: `plane:${plane.id}`
        });

        if (!drawn) {
            const p = planePalette(plane.slot, plane.hitFlash);

            ctx.save();
            ctx.scale(planeModelScale, planeModelScale);
            drawBiplaneModel(ctx, p, elapsed, plane.abandoned);
            ctx.restore();
        }

        if (plane.boost > 0) {
            ctx.fillStyle = "rgba(251, 146, 60, 0.85)";
            ctx.beginPath();
            ctx.moveTo(-28, -6);
            ctx.lineTo(-48 - Math.random() * 10, 0);
            ctx.lineTo(-28, 6);
            ctx.closePath();
            ctx.fill();
        }
    }

    function drawPterodactyl(ctx, plane, elapsed) {
        const state = plane.abandoned ? "abandoned" : "flying";
        const drawn = window.myakAtlas?.draw(ctx, "pterodactyl", state, elapsed, {
            slot: plane.slot,
            palette: planePalette(plane.slot, 0),
            scale: planeModelScale,
            flash: plane.hitFlash > 0,
            instance: plane,
            key: `plane:${plane.id}`
        });

        if (!drawn) {
            const p = planePalette(plane.slot, plane.hitFlash);

            ctx.save();
            ctx.scale(planeModelScale, planeModelScale);
            drawPterodactylModel(ctx, p, elapsed, plane.abandoned);
            ctx.restore();
        }

        if (plane.charge > 0) {
            ctx.strokeStyle = `rgba(250, 204, 21, ${0.25 + plane.charge * 0.65})`;
            ctx.lineWidth = 2 + plane.charge * 2;
            ctx.beginPath();
            ctx.arc(0, 0, 30 + plane.charge * 8, 0, Math.PI * 2);
            ctx.stroke();

            ctx.beginPath();
            ctx.moveTo(30, 0);
            ctx.lineTo(30 + 45 * plane.charge, 0);
            ctx.stroke();
        }

        if (plane.dashCooldown > 2.25) {
            ctx.fillStyle = "rgba(167, 243, 208, 0.7)";
            ctx.beginPath();
            ctx.moveTo(-30, -5);
            ctx.lineTo(-50, 0);
            ctx.lineTo(-30, 5);
            ctx.closePath();
            ctx.fill();
        }
    }

    // Купол из набедренной повязки, стропы и поднятые к ним руки.
    function drawLoinclothCanopy(ctx, p, billow) {
        // Купол из повязки.
        ctx.beginPath();
        ctx.moveTo(-26, -14);
        ctx.bezierCurveTo(-18, -34 - billow, 14, -36 - billow, 26, -16);
        ctx.quadraticCurveTo(18, -10 + billow * 0.4, 8, -12);
        ctx.quadraticCurveTo(0, -14 - billow * 0.3, -8, -11);
        ctx.quadraticCurveTo(-18, -9 - billow * 0.4, -26, -14);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.6;
        ctx.stroke();

        // Командные полосы на ткани.
        ctx.strokeStyle = p.accent;
        ctx.lineWidth = 2.2;
        ctx.beginPath();
        ctx.moveTo(-14, -26);
        ctx.lineTo(-9, -12.5);
        ctx.moveTo(2, -30);
        ctx.lineTo(1, -13);
        ctx.moveTo(17, -26);
        ctx.lineTo(13, -13);
        ctx.stroke();

        // Стропы к рукам.
        ctx.strokeStyle = p.hide;
        ctx.lineWidth = 1.1;
        ctx.beginPath();
        ctx.moveTo(-26, -14);
        ctx.lineTo(-6, -9);
        ctx.moveTo(26, -16);
        ctx.lineTo(8, -9);
        ctx.stroke();

        // Руки, поднятые к стропам.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 3.4;
        ctx.lineCap = "round";
        ctx.beginPath();
        ctx.moveTo(-2, -2.5);
        ctx.lineTo(-6, -9);
        ctx.moveTo(4.5, -2);
        ctx.lineTo(8, -9);
        ctx.stroke();
        ctx.strokeStyle = p.accent;
        ctx.lineWidth = 1.8;
        ctx.stroke();

        // Кисти.
        ctx.fillStyle = p.accent;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1;
        for (const hand of [[-6, -9], [8, -9]]) {
            ctx.beginPath();
            ctx.arc(hand[0], hand[1], 1.6, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
        }
    }

    // Наездник птеродактиля: под куполом из повязки, в свободном падении или
    // бегом. Купол и стропы рисуются только в состоянии «парашют».
    function drawEjectedNative(ctx, p, elapsed, canopy = true, running = false) {
        const sway = canopy ? Math.sin(elapsed * 1.6) * 0.10 : Math.sin(elapsed * 3.2) * 0.16;
        const billow = Math.sin(elapsed * 2.2) * 1.6;
        const legSwing = Math.sin(elapsed * (running ? 11 : 1.8) + 0.6)
            * (running ? 5.5 : 2.4);
        ctx.save();
        ctx.rotate(sway);

        if (running) {
            ctx.translate(0, -Math.abs(Math.sin(elapsed * 11)) * 2.2);
        }

        if (canopy) {
            drawLoinclothCanopy(ctx, p, billow);
        } else if (running) {
            // На бегу руки согнуты и работают в такт ногам.
            const armSwing = Math.sin(elapsed * 11 + 0.6) * 4;
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 3.4;
            ctx.lineCap = "round";
            ctx.beginPath();
            ctx.moveTo(-2, -2.5);
            ctx.lineTo(-7 - armSwing, 1.5);
            ctx.moveTo(4.5, -2);
            ctx.lineTo(6 + armSwing, 2.5);
            ctx.stroke();
            ctx.strokeStyle = p.accent;
            ctx.lineWidth = 1.8;
            ctx.stroke();
        } else {
            // В свободном падении руки разведены, строп и купола нет.
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 3.4;
            ctx.lineCap = "round";
            ctx.beginPath();
            ctx.moveTo(-2, -2.5);
            ctx.lineTo(-13, -5);
            ctx.moveTo(4.5, -2);
            ctx.lineTo(15, -4.5);
            ctx.stroke();
            ctx.strokeStyle = p.accent;
            ctx.lineWidth = 1.8;
            ctx.stroke();

            ctx.fillStyle = p.accent;
            ctx.strokeStyle = p.ink;
            ctx.lineWidth = 1;
            for (const hand of [[-13, -5], [15, -4.5]]) {
                ctx.beginPath();
                ctx.arc(hand[0], hand[1], 1.6, 0, Math.PI * 2);
                ctx.fill();
                ctx.stroke();
            }
        }

        // Торс в профиль.
        ctx.fillStyle = p.accent;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.3;
        ctx.beginPath();
        ctx.moveTo(0, -3);
        ctx.bezierCurveTo(-4, -3, -7, 2, -8, 7);
        ctx.bezierCurveTo(-9, 10, -7, 12.5, -3, 13);
        ctx.bezierCurveTo(1, 13.5, 5, 11.5, 6, 8);
        ctx.bezierCurveTo(7, 4, 6, 0, 4, -2);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Попа ниже повязки — округлый выступ назад.
        ctx.beginPath();
        ctx.moveTo(-6, 10);
        ctx.bezierCurveTo(-11, 11, -12.5, 15.5, -8, 17);
        ctx.bezierCurveTo(-4.5, 18, -0.5, 16, 0.5, 13.5);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        // Набедренная повязка на поясе, поверх спины и попы.
        ctx.beginPath();
        ctx.moveTo(-8, 7);
        ctx.lineTo(6, 8);
        ctx.lineTo(5, 11.5);
        ctx.lineTo(-8, 10.5);
        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.stroke();

        // Складка на попе.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(-8, 13.5);
        ctx.quadraticCurveTo(-5, 15.4, -1.5, 14.2);
        ctx.stroke();

        // Ноги болтаются.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 3.2;
        ctx.lineCap = "round";
        ctx.beginPath();
        ctx.moveTo(-3, 15);
        ctx.quadraticCurveTo(-7 + legSwing, 19.5, -9 + legSwing, 20.5);
        ctx.moveTo(3.5, 13.5);
        ctx.quadraticCurveTo(8 - legSwing, 19.5, 10 - legSwing, 19.5);
        ctx.stroke();
        ctx.strokeStyle = p.accent;
        ctx.lineWidth = 1.7;
        ctx.stroke();

        // Ступни.
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 2.2;
        ctx.beginPath();
        ctx.moveTo(-9 + legSwing, 20.5);
        ctx.lineTo(-11.5 + legSwing, 21);
        ctx.moveTo(10 - legSwing, 19.5);
        ctx.lineTo(12 - legSwing, 19.8);
        ctx.stroke();

        // Голова.
        ctx.fillStyle = p.accent;
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 1.3;
        ctx.beginPath();
        ctx.arc(2, -6.8, 4.4, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        // Волосы.
        ctx.fillStyle = p.ink;
        ctx.beginPath();
        ctx.arc(2, -7.8, 4.5, Math.PI * 0.88, Math.PI * 2.08);
        ctx.closePath();
        ctx.fill();

        // Борода.
        ctx.beginPath();
        ctx.moveTo(5, -3.4);
        ctx.quadraticCurveTo(6.6, -0.5, 3.4, -1.2);
        ctx.lineTo(3.8, -4.2);
        ctx.closePath();
        ctx.fill();

        // Глаз.
        ctx.beginPath();
        ctx.arc(4.6, -7.2, 0.8, 0, Math.PI * 2);
        ctx.fill();

        ctx.restore();
    }

    function drawPlaneLabel(ctx, game, plane, state) {
        const yourSlot = state.yourSlot || 0;
        const width = 62;
        const healthRatio = Math.max(0, Math.min(1, plane.health / plane.maxHealth));
        const barColor = healthRatio > 0.55 ? "#4ade80" : healthRatio > 0.25 ? "#facc15" : "#f87171";
        const isLocal = plane.slot === yourSlot;
        const label = plane.isBot ? t("БОТ") : isLocal ? t("ВЫ") : t("СОПЕРНИК");
        const labelColor = isLocal ? "#bae6fd" : "#fecaca";

        // Полоски живут в мировых единицах, поэтому на мелком звене они
        // истончаются до пикселя. Компенсируем масштабом камеры, но в
        // разумных пределах, иначе индикатор перестаёт влезать в силуэт.
        const zoom = Math.min(1.8, Math.max(1, 1 / (game.view.scale || 1)));

        ctx.fillStyle = "rgba(2, 6, 23, 0.65)";
        ctx.fillRect(plane.x - width / 2, plane.y - 48, width, 7);
        ctx.fillStyle = barColor;
        ctx.fillRect(plane.x - width / 2 + 1, plane.y - 47, (width - 2) * healthRatio, 5);

        // Перезарядка: между полосой здоровья и корпусом, чтобы её не
        // перекрывал никнейм над аппаратом. Ширина и отступы совпадают
        // с полосой здоровья, иначе трек читается как вторая «пустая» шкала.
        if (plane.kind === "biplane" && plane.reload > 0 && plane.reloadDuration > 0) {
            const reloadWidth = width;
            const reloadHeight = Math.round(5 * Math.min(1.4, zoom));
            const reloadTop = plane.y - 40;
            const progress = Math.max(0, Math.min(1, 1 - (plane.reload / plane.reloadDuration)));

            ctx.fillStyle = "rgba(2, 6, 23, 0.72)";
            pathRoundRect(
                ctx,
                plane.x - reloadWidth / 2,
                reloadTop,
                reloadWidth,
                reloadHeight,
                Math.min(2, reloadHeight / 2));
            ctx.fill();

            ctx.fillStyle = "#7dd3fc";
            pathRoundRect(
                ctx,
                plane.x - reloadWidth / 2 + 1,
                reloadTop + 1,
                (reloadWidth - 2) * progress,
                Math.max(1, reloadHeight - 2),
                1);
            ctx.fill();
        }

        const abilityCooldown = plane.kind === "biplane"
            ? (plane.boostCooldown || 0)
            : (plane.dashCooldown || 0);
        const abilityDuration = plane.abilityCooldownDuration || 1;

        if (abilityCooldown > 0) {
            const abilityWidth = 54;
            const progress = Math.max(0, Math.min(1, 1 - abilityCooldown / abilityDuration));

            ctx.fillStyle = "rgba(2, 6, 23, 0.72)";
            pathRoundRect(ctx, plane.x - abilityWidth / 2, plane.y + 52, abilityWidth, 5, 2);
            ctx.fill();
            ctx.fillStyle = "#facc15";
            pathRoundRect(
                ctx,
                plane.x - abilityWidth / 2 + 1,
                plane.y + 53,
                (abilityWidth - 2) * progress,
                3,
                1);
            ctx.fill();
        }

        ctx.font = "600 13px 'Segoe UI', sans-serif";
        ctx.textAlign = "center";
        ctx.lineWidth = 3;
        ctx.strokeStyle = activePalette.ink;
        ctx.strokeText(label, plane.x, plane.y - 55);
        ctx.fillStyle = labelColor;
        ctx.fillText(label, plane.x, plane.y - 55);

        if (plane.abandoned) {
            ctx.font = "600 10px 'Segoe UI', sans-serif";
            ctx.fillStyle = "rgba(238, 247, 252, 0.9)";
            ctx.lineWidth = 3;
            ctx.strokeStyle = activePalette.ink;
            ctx.strokeText(t("БЕЗ ЛЁТЧИКА"), plane.x, plane.y + 62);
            ctx.fillText(t("БЕЗ ЛЁТЧИКА"), plane.x, plane.y + 62);
        }

        if (plane.protection > 0) {
            ctx.save();
            ctx.strokeStyle = "rgba(125, 211, 252, 0.8)";
            ctx.lineWidth = 2;
            ctx.setLineDash([6, 6]);
            ctx.beginPath();
            ctx.arc(plane.x, plane.y, 37, 0, Math.PI * 2);
            ctx.stroke();
            ctx.restore();
        }

        if (plane.kind === "biplane") {
            drawAmmo(ctx, plane);
        }
    }

    function drawAmmo(ctx, plane) {
        if (!plane.magazine) {
            return;
        }

        const pipRadius = 2.6;
        const gap = 8.5;
        const total = plane.magazine;
        const startX = plane.x - ((total - 1) * gap) / 2;
        // Выше никнейма: раньше горошины ложились прямо на буквы.
        const y = plane.y - 70;

        for (let i = 0; i < total; i += 1) {
            ctx.beginPath();
            ctx.arc(startX + i * gap, y, pipRadius, 0, Math.PI * 2);
            ctx.fillStyle = i < plane.ammo ? "#e2e8f0" : "rgba(148, 163, 184, 0.28)";
            ctx.fill();
        }
    }

    // Купол парашюта лётчика биплана: секции ткани и стропы к подвеске.
    function drawPilotCanopy(ctx, p, elapsed, radius, edgeY, harnessY) {
        const billow = Math.sin(elapsed * 2.4) * 1.5;

        ctx.beginPath();
        ctx.moveTo(-radius, edgeY);
        ctx.bezierCurveTo(
            -radius * 0.55, edgeY - radius * 0.68 - billow,
            radius * 0.55, edgeY - radius * 0.68 - billow,
            radius, edgeY);

        const steps = 4;
        for (let i = 1; i <= steps; i += 1) {
            const x0 = radius - (2 * radius) * (i - 1) / steps;
            const x1 = radius - (2 * radius) * i / steps;
            ctx.quadraticCurveTo((x0 + x1) / 2, edgeY - radius * 0.07, x1, edgeY);
        }

        ctx.closePath();
        ctx.fillStyle = p.body;
        ctx.fill();
        ctx.strokeStyle = p.ink;
        ctx.lineWidth = 2;
        ctx.stroke();

        // Полосы купола.
        ctx.strokeStyle = p.accent;
        ctx.lineWidth = 2;
        for (let i = 1; i < steps; i += 1) {
            const x = -radius + (2 * radius) * i / steps;
            ctx.beginPath();
            ctx.moveTo(0, edgeY - radius * 0.62);
            ctx.lineTo(x, edgeY);
            ctx.stroke();
        }

        // Стропы к подвеске.
        ctx.strokeStyle = p.accent;
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(-radius, edgeY);
        ctx.lineTo(0, harnessY);
        ctx.lineTo(radius, edgeY);
        ctx.moveTo(0, edgeY);
        ctx.lineTo(0, harnessY);
        ctx.stroke();
    }

    function drawPilot(ctx, game, pilot, state) {
        if (pilot.state === "inplane" || pilot.state === "waiting") {
            return;
        }

        const elapsed = state.elapsed || 0;
        const facing = pilot.facing >= 0 ? 1 : -1;
        const x = pilot.x;
        const y = pilot.y;

        // У птеродактиля катапультируется наездник: свободное падение,
        // купол из повязки и бег по земле — три разных рисунка.
        if (pilot.kind === "pterodactyl") {
            const running = pilot.state === "onground";
            const drawn = window.myakAtlas?.draw(ctx, "pilot-pterodactyl", pilot.state, elapsed, {
                slot: pilot.slot,
                palette: planePalette(pilot.slot, 0),
                x,
                y: y - 4,
                scale: running ? 0.9 : 0.8,
                scaleY: 0.8,
                facing,
                instance: pilot,
                key: `pilot:${pilot.slot}:${pilot.kind}`
            });

            if (drawn) {
                return;
            }

            const nativePalette = planePalette(pilot.slot, 0);
            const canopy = pilot.state === "parachuting";

            ctx.save();
            ctx.translate(x, y - 4);
            ctx.scale(facing * (running ? 0.9 : 0.8), 0.8);
            drawEjectedNative(ctx, nativePalette, elapsed, canopy, running);
            ctx.restore();
            return;
        }

        const color = slotColor(pilot.slot);
        const p = pilotPalette(pilot.slot);
        const size = pilotRadius * 2.4;

        // Свободное падение: полосы скорости над лётчиком.
        if (pilot.state === "falling") {
            const vy = pilot.vy || 0;
            const safe = state.safeLandingSpeed || 240;
            const danger = Math.max(0, Math.min(1, vy / (safe * 2)));
            const lines = 1 + Math.round(danger * 3);

            ctx.strokeStyle = vy > safe ? "rgba(248, 113, 113, 0.85)" : "rgba(74, 222, 128, 0.85)";
            ctx.lineWidth = 2;

            for (let i = 0; i < lines; i += 1) {
                const offset = i * 7;

                ctx.beginPath();
                ctx.moveTo(x - 8, y - 16 - offset);
                ctx.lineTo(x, y - 8 - offset);
                ctx.lineTo(x + 8, y - 16 - offset);
                ctx.stroke();
            }
        }

        // Бег по земле: пыль из-под ног.
        if (pilot.state === "onground") {
            ctx.fillStyle = "rgba(148, 163, 184, 0.35)";
            for (let i = 0; i < 3; i += 1) {
                const age = (elapsed * 3 + i / 3) % 1;
                ctx.beginPath();
                ctx.arc(x - facing * (5 + age * 18), y + 6 - age * 3, 1.5 + age * 2.5, 0, Math.PI * 2);
                ctx.fill();
            }
        }

        ctx.save();
        ctx.translate(x, y);
        ctx.scale(facing, 1);

        const halo = Math.max(pilotRadius * 1.6, 13 / game.view.scale);
        ctx.fillStyle = "rgba(248, 250, 252, 0.16)";
        ctx.beginPath();
        ctx.arc(0, -pilotRadius * 0.2, halo, 0, Math.PI * 2);
        ctx.fill();

        if (pilot.state === "parachuting") {
            drawPilotCanopy(ctx, p, elapsed, size * 0.82, -size * 1.72, -size * 0.2);
        }

        // Поза лётчика: кувырок в падении, покачивание под куполом, наклон
        // и подскок на бегу. Спрайт даёт тело, поворот — состояние.
        let rotation = 0;
        let lift = 0;

        if (pilot.state === "falling") {
            rotation = Math.sin(elapsed * 6) * 0.7;
        } else if (pilot.state === "parachuting") {
            rotation = Math.sin(elapsed * 1.4) * 0.08;
        } else if (pilot.state === "onground") {
            rotation = 0.12;
            lift = -Math.abs(Math.sin(elapsed * 11)) * 2.2;
        }

        ctx.save();
        ctx.translate(0, lift);
        ctx.rotate(rotation);

        const drawn = window.myakAtlas?.draw(ctx, "pilot-biplane", pilot.state, elapsed, {
            slot: pilot.slot,
            palette: p,
            scale: size / 16,
            instance: pilot,
            key: `pilot:${pilot.slot}:${pilot.kind}`
        });

        if (!drawn) {
            // Запасная фигура, если атлас лётчика не загрузился.
            ctx.fillStyle = "#f8fafc";
            ctx.beginPath();
            ctx.arc(0, -pilotRadius * 0.9, pilotRadius * 0.55, 0, Math.PI * 2);
            ctx.fill();

            ctx.fillStyle = color;
            pathRoundRect(ctx, -pilotRadius * 0.5, -pilotRadius * 0.35, pilotRadius, pilotRadius * 1.7, 3);
            ctx.fill();

            if (pilot.state === "onground") {
                const stride = Math.sin(elapsed * 11) * 3;
                ctx.strokeStyle = color;
                ctx.lineWidth = 2;
                ctx.beginPath();
                ctx.moveTo(-2, pilotRadius * 1.25);
                ctx.lineTo(-5 + stride, pilotRadius * 2.1);
                ctx.moveTo(2, pilotRadius * 1.25);
                ctx.lineTo(5 - stride, pilotRadius * 2.1);
                ctx.stroke();
            }
        }

        ctx.restore();
        ctx.restore();
    }

    function drawParticles(ctx, particles) {
        for (const particle of particles) {
            ctx.globalAlpha = Math.max(0, Math.min(1, particle.alpha));
            ctx.fillStyle = particle.color;
            ctx.beginPath();
            ctx.arc(particle.x, particle.y, Math.max(0.5, particle.size), 0, Math.PI * 2);
            ctx.fill();
        }

        ctx.globalAlpha = 1;
    }

    function handleEvents(game, state) {
        const audio = window.myakAudio;
        const finished = state.status === "finished" || state.winnerSlot >= 0;
        const introOpen = !!(state.training && state.training.intro);
        const active = state.status === "playing" && !finished && !introOpen;

        if (audio) {
            // Тема может играть и в бою, но во время сражения она приглушена.
            // На паузе, в окне обучения и после матча звуки событий замолкают.
            audio.setBattleMode(active);
            audio.setEffectsPaused(!active);

            if (finished) {
                if (!game.resultPlayed) {
                    audio.playEffect("result");
                    game.resultPlayed = true;
                }
            } else if (game.resultPlayed) {
                audio.stopResult();
                game.resultPlayed = false;
            }
        }

        // События последнего кадра не повторяются на паузе и после финиша.
        const processEvents = active || (finished && !game.finishedEventsProcessed);

        if (!processEvents) {
            return;
        }

        game.finishedEventsProcessed = finished;
        const eventAudio = active ? audio : null;

        for (const event of state.events || []) {
            const color = slotColor(event.slot);

            switch (event.type) {
                case "shot":
                    spawnParticles(game, event.x, event.y, 3, color, 90, 0.18, 2.5);
                    eventAudio?.playEffect("shot");
                    break;
                case "hit":
                    spawnParticles(game, event.x, event.y, 10, "#fbbf24", 170, 0.35, 3);
                    eventAudio?.playEffect("hit");
                    break;
                case "explosion":
                    spawnParticles(game, event.x, event.y, 34, "#fb923c", 300, 0.8, 4.5);
                    spawnParticles(game, event.x, event.y, 12, "#fde68a", 180, 0.6, 3.5);
                    eventAudio?.playEffect("explosion");
                    break;
                case "crash":
                    spawnParticles(game, event.x, event.y, 24, "#94a3b8", 220, 0.7, 4);
                    eventAudio?.playEffect("planeCrash");
                    break;
                case "boost":
                    spawnParticles(game, event.x, event.y, 12, "#22d3ee", 180, 0.45, 3);
                    break;
                case "dash":
                    spawnParticles(game, event.x, event.y, 10, "#a7f3d0", 220, 0.35, 3);
                    break;
                case "respawn":
                case "towerReached":
                    spawnParticles(game, event.x, event.y, 18, "#facc15", 150, 0.6, 3.5);
                    break;
                case "reloadStarted":
                    spawnParticles(game, event.x, event.y, 4, "#facc15", 60, 0.3, 2.5);
                    break;
                case "reloadFinished":
                    spawnParticles(game, event.x, event.y, 8, "#e2e8f0", 100, 0.35, 2.5);
                    break;
                case "eject":
                    spawnParticles(game, event.x, event.y, 10, color, 130, 0.4, 3);
                    eventAudio?.playEffect("eject");
                    break;
                case "reenter":
                    spawnParticles(game, event.x, event.y, 10, color, 130, 0.4, 3);
                    break;
                case "landed":
                    spawnParticles(game, event.x, event.y, 8, "#4ade80", 110, 0.4, 2.5);
                    break;
                case "parachuteOpened":
                    spawnParticles(game, event.x, event.y - 26, 14, "#e2e8f0", 130, 0.5, 3);
                    break;
                case "parachuteClosed":
                    spawnParticles(game, event.x, event.y - 26, 8, "#94a3b8", 90, 0.35, 2.5);
                    break;
                case "parachuteDestroyed":
                    spawnParticles(game, event.x, event.y, 16, "#f87171", 170, 0.5, 3);
                    spawnParticles(game, event.x, event.y, 8, "#e2e8f0", 110, 0.4, 2.5);
                    break;
                case "pilotKilled":
                    spawnParticles(game, event.x, event.y, 22, "#f87171", 210, 0.6, 3.5);
                    spawnParticles(game, event.x, event.y, 8, "#fecaca", 120, 0.45, 2.5);

                    if (event.value === 1) {
                        eventAudio?.playEffect("pilotCrash");
                    }

                    break;
                case "spearThrown":
                    eventAudio?.playEffect("spearThrown");
                    break;
                case "lightningStrike":
                    spawnParticles(game, event.x, event.y, 28, "#e0f2fe", 340, 0.55, 3.5);
                    spawnParticles(game, event.x, event.y, 14, "#93c5fd", 200, 0.5, 3);
                    break;
                default:
                    break;
            }
        }
    }

    function spawnParticles(game, x, y, count, color, speed, life, size) {
        for (let i = 0; i < count; i += 1) {
            const angle = Math.random() * Math.PI * 2;
            const velocity = speed * (0.25 + Math.random() * 0.75);
            const particleLife = life * (0.6 + Math.random() * 0.4);

            game.particles.push({
                x,
                y,
                vx: Math.cos(angle) * velocity,
                vy: Math.sin(angle) * velocity,
                life: particleLife,
                maxLife: particleLife,
                alpha: 1,
                size: size * (0.6 + Math.random() * 0.4),
                color
            });
        }

        if (game.particles.length > 600) {
            game.particles.splice(0, game.particles.length - 600);
        }
    }

    function updateParticles(game, dt) {
        for (let i = game.particles.length - 1; i >= 0; i -= 1) {
            const particle = game.particles[i];
            particle.life -= dt;

            if (particle.life <= 0) {
                game.particles.splice(i, 1);
                continue;
            }

            particle.x += particle.vx * dt;
            particle.y += particle.vy * dt;
            particle.vx *= Math.max(0, 1 - 3 * dt);
            particle.vy *= Math.max(0, 1 - 3 * dt);
            particle.alpha = particle.life / particle.maxLife;
        }
    }

    function resetTouchInput(game) {
        game.touch.moveX = 0;
        game.touch.moveY = 0;
        game.touch.moveActive = false;
        game.touch.aimX = 0;
        game.touch.aimY = 0;
        game.touch.aimActive = false;
        game.touch.fire = false;
        game.touch.thrust = 0;
        game.abilityPressed = false;

        if (game.touch.gasLocked) {
            setGasLocked(game, false);
        }

        game.touch.lastGasTapAt = 0;

        game.touchUi?.stick?.classList.remove("is-active");
        game.touchUi?.throwStick?.classList.remove("is-active");
        game.touchUi?.steerStick?.classList.remove("is-active");
        document.querySelectorAll(".touch-stick-knob").forEach((knob) => {
            knob.style.transform = "";
        });
    }

    function isPterodactyl(game) {
        const state = game.state;
        if (!state) {
            return false;
        }

        const plane = (state.planes || []).find((item) => item.slot === state.yourSlot);
        const pilot = (state.pilots || []).find((item) => item.slot === state.yourSlot);
        return (plane?.kind || pilot?.kind) === "pterodactyl";
    }

    /**
     * Включает и выключает длинный газ классического биплана: двойное
     * касание оставляет тягу включённой, следующее касание её снимает.
     */
    function setGasLocked(game, locked) {
        game.touch.gasLocked = locked;
        game.touch.thrust = locked ? 1 : 0;
        game.touchUi?.gas?.classList.toggle("touch-gas-locked", locked);
    }

    function attachTouchControls(game) {
        const container = document.querySelector(".touch-controls");
        if (!container) {
            return;
        }

        container.dataset.biplaneControl = game.biplaneControl || "modern";
        window.myakControlLayout?.applyGame(container);

        const cleanups = [];
        const zone = container.querySelector("[data-touch-zone='move']");
        const stick = zone?.querySelector("[data-touch-stick='move']");
        const knob = stick?.querySelector(".touch-stick-knob");
        const throwZone = container.querySelector("[data-touch-zone='throw']");
        const throwStick = throwZone?.querySelector("[data-touch-stick='throw']");
        const throwArrow = throwStick?.querySelector(".throw-arrow");
        const steerZone = container.querySelector("[data-touch-zone='steer']");
        const steerStick = steerZone?.querySelector("[data-touch-stick='steer']");
        const steerKnob = steerStick?.querySelector(".touch-stick-knob");
        const contextButton = container.querySelector("[data-touch-action='context']");
        const reloadButton = container.querySelector("[data-touch-action='reload']");
        const abilityButton = container.querySelector("[data-touch-action='ability']");

        game.touchUi = {
            container,
            stick,
            context: contextButton,
            reload: reloadButton,
            ability: abilityButton,
            gas: container.querySelector("[data-touch-action='gas']"),
            throwStick,
            steerStick,
            arrow: throwArrow || null
        };

        if (zone && stick) {
            let pointerId = null;
            let centerX = 0;
            let centerY = 0;
            let radius = 1;

            const update = (event) => {
                let dx = event.clientX - centerX;
                let dy = event.clientY - centerY;
                const length = Math.hypot(dx, dy);

                if (length > radius) {
                    dx = (dx / length) * radius;
                    dy = (dy / length) * radius;
                }

                if (knob) {
                    knob.style.transform = `translate(${dx}px, ${dy}px)`;
                }

                const x = dx / radius;
                const y = dy / radius;
                const active = Math.hypot(x, y) > 0.12;
                game.touch.moveX = active ? x : 0;
                game.touch.moveY = active ? y : 0;
            };

            const reset = () => {
                pointerId = null;
                stick.classList.remove("is-active");

                if (knob) {
                    knob.style.transform = "";
                }

                game.touch.moveX = 0;
                game.touch.moveY = 0;
                game.touch.moveActive = false;
            };

            const onDown = (event) => {
                if (pointerId !== null) {
                    return;
                }

                pointerId = event.pointerId;
                centerX = event.clientX;
                centerY = event.clientY;
                game.touch.moveActive = true;

                const zoneRect = zone.getBoundingClientRect();
                stick.style.left = `${centerX - zoneRect.left}px`;
                stick.style.top = `${centerY - zoneRect.top}px`;
                radius = Math.max(1, stick.getBoundingClientRect().width * 0.36);
                stick.classList.add("is-active");
                zone.setPointerCapture?.(event.pointerId);
                update(event);
                event.preventDefault();
            };

            const onMove = (event) => {
                if (event.pointerId !== pointerId) {
                    return;
                }

                update(event);
                event.preventDefault();
            };

            const onUp = (event) => {
                if (event.pointerId === pointerId) {
                    reset();
                }
            };

            const onCancel = (event) => {
                if (event.pointerId === pointerId) {
                    reset();
                }
            };

            zone.addEventListener("pointerdown", onDown);
            zone.addEventListener("pointermove", onMove);
            zone.addEventListener("pointerup", onUp);
            zone.addEventListener("pointercancel", onCancel);
            zone.addEventListener("lostpointercapture", onCancel);

            cleanups.push(() => {
                zone.removeEventListener("pointerdown", onDown);
                zone.removeEventListener("pointermove", onMove);
                zone.removeEventListener("pointerup", onUp);
                zone.removeEventListener("pointercancel", onCancel);
                zone.removeEventListener("lostpointercapture", onCancel);
            });
        }

        if (steerZone && steerStick) {
            let pointerId = null;
            let centerX = 0;
            let radius = 1;

            const update = (event) => {
                const rect = steerStick.getBoundingClientRect();
                radius = Math.max(1, rect.width * 0.4);
                const dx = clamp(event.clientX - centerX, -radius, radius);

                if (steerKnob) {
                    steerKnob.style.transform = `translate(${dx}px, 0px)`;
                }

                game.touch.moveX = Math.abs(dx / radius) > 0.12 ? dx / radius : 0;
            };

            const reset = () => {
                pointerId = null;
                steerStick.classList.remove("is-active");

                if (steerKnob) {
                    steerKnob.style.transform = "";
                }

                game.touch.moveX = 0;
            };

            const onDown = (event) => {
                if (pointerId !== null) {
                    return;
                }

                pointerId = event.pointerId;
                centerX = event.clientX;
                const zoneRect = steerZone.getBoundingClientRect();
                steerStick.style.left = `${centerX - zoneRect.left}px`;
                steerStick.classList.add("is-active");
                steerZone.setPointerCapture?.(event.pointerId);
                update(event);
                event.preventDefault();
            };

            const onMove = (event) => {
                if (event.pointerId === pointerId) {
                    update(event);
                    event.preventDefault();
                }
            };

            const onUp = (event) => {
                if (event.pointerId === pointerId) {
                    reset();
                }
            };

            steerZone.addEventListener("pointerdown", onDown);
            steerZone.addEventListener("pointermove", onMove);
            steerZone.addEventListener("pointerup", onUp);
            steerZone.addEventListener("pointercancel", onUp);
            steerZone.addEventListener("lostpointercapture", onUp);

            cleanups.push(() => {
                steerZone.removeEventListener("pointerdown", onDown);
                steerZone.removeEventListener("pointermove", onMove);
                steerZone.removeEventListener("pointerup", onUp);
                steerZone.removeEventListener("pointercancel", onUp);
                steerZone.removeEventListener("lostpointercapture", onUp);
            });
        }

        const updateThrowAim = (event) => {
            if (!throwStick) {
                return;
            }

            const rect = throwStick.getBoundingClientRect();
            const dx = event.clientX - (rect.left + rect.width / 2);
            const dy = event.clientY - (rect.top + rect.height / 2);

            if (Math.hypot(dx, dy) < 6) {
                return;
            }

            const state = game.state;
            const plane = state && (state.planes || []).find(
                (item) => item.slot === state.yourSlot);

            if (!plane) {
                return;
            }

            game.touch.aimX = plane.x + dx * 10;
            game.touch.aimY = plane.y + dy * 10;
            game.touch.aimActive = true;
        };

        if (throwZone && throwStick) {
            let pointerId = null;

            const reset = () => {
                pointerId = null;
                throwStick.classList.remove("is-active");
                game.touch.fire = false;
                game.touch.aimActive = false;
            };

            const onDown = (event) => {
                if (pointerId !== null) {
                    return;
                }

                pointerId = event.pointerId;
                const zoneRect = throwZone.getBoundingClientRect();
                throwStick.style.left = `${event.clientX - zoneRect.left}px`;
                throwStick.style.top = `${event.clientY - zoneRect.top}px`;
                throwStick.classList.add("is-active");
                throwZone.setPointerCapture?.(event.pointerId);
                game.touch.fire = true;
                updateThrowAim(event);
                window.myakTelegram?.haptic?.("selectionChanged");
                event.preventDefault();
            };

            const onMove = (event) => {
                if (event.pointerId !== pointerId) {
                    return;
                }

                updateThrowAim(event);
                event.preventDefault();
            };

            const onUp = (event) => {
                if (event.pointerId === pointerId) {
                    reset();
                }
            };

            throwZone.addEventListener("pointerdown", onDown);
            throwZone.addEventListener("pointermove", onMove);
            throwZone.addEventListener("pointerup", onUp);
            throwZone.addEventListener("pointercancel", onUp);
            throwZone.addEventListener("lostpointercapture", onUp);

            cleanups.push(() => {
                throwZone.removeEventListener("pointerdown", onDown);
                throwZone.removeEventListener("pointermove", onMove);
                throwZone.removeEventListener("pointerup", onUp);
                throwZone.removeEventListener("pointercancel", onUp);
                throwZone.removeEventListener("lostpointercapture", onUp);
            });
        }

        container.querySelectorAll("[data-touch-action]").forEach((button) => {
            const action = button.dataset.touchAction;
            let pointerId = null;

            const onDown = (event) => {
                if (pointerId !== null) {
                    return;
                }

                pointerId = event.pointerId;
                button.setPointerCapture?.(event.pointerId);
                event.preventDefault();
                window.myakTelegram?.haptic?.("selectionChanged");

                switch (action) {
                    case "fire":
                        game.touch.fire = true;

                        if (isPterodactyl(game)) {
                            updateThrowAim(event);
                        }

                        break;
                    case "ability":
                        game.abilityPressed = true;
                        break;
                    case "gas": {
                        if (game.touch.gasLocked) {
                            // Следующее касание снимает длинный газ.
                            setGasLocked(game, false);
                            game.touch.lastGasTapAt = 0;
                            break;
                        }

                        const now = performance.now();
                        const doubleTap = now - (game.touch.lastGasTapAt || 0) <= 320;

                        if (doubleTap) {
                            // Двойное касание включает газ до следующего нажатия.
                            setGasLocked(game, true);
                            game.touch.lastGasTapAt = 0;
                        } else {
                            game.touch.thrust = 1;
                            game.touch.lastGasTapAt = now;
                        }

                        break;
                    }
                    case "reload":
                        game.reloadPressed = true;
                        break;
                    case "context": {
                        const mode = button.dataset.touchState;

                        if (mode === "eject" || mode === "reenter") {
                            game.ejectPressed = true;
                        } else if (mode === "open" || mode === "close") {
                            game.parachutePressed = true;
                        }

                        break;
                    }
                    case "pause":
                        game.dotNetRef.invokeMethodAsync("TogglePause");
                        break;
                    default:
                        break;
                }
            };

            const onMove = (event) => {
                if (event.pointerId !== pointerId) {
                    return;
                }

                if (action === "fire" && isPterodactyl(game)) {
                    updateThrowAim(event);
                    event.preventDefault();
                }
            };

            const release = (event) => {
                if (event.pointerId !== pointerId) {
                    return;
                }

                pointerId = null;

                if (action === "fire") {
                    game.touch.fire = false;
                    game.touch.aimActive = false;
                }

                if (action === "gas" && !game.touch.gasLocked) {
                    game.touch.thrust = 0;
                }
            };

            button.addEventListener("pointerdown", onDown);
            button.addEventListener("pointermove", onMove);
            button.addEventListener("pointerup", release);
            button.addEventListener("pointercancel", release);
            button.addEventListener("lostpointercapture", release);

            cleanups.push(() => {
                button.removeEventListener("pointerdown", onDown);
                button.removeEventListener("pointermove", onMove);
                button.removeEventListener("pointerup", release);
                button.removeEventListener("pointercancel", release);
                button.removeEventListener("lostpointercapture", release);
            });
        });

        game.detachTouchControls = () => {
            cleanups.forEach((cleanup) => cleanup());
            game.touchUi = null;
            game.detachTouchControls = null;
        };
    }

    function updateTouchUi(game, state) {
        const ui = game.touchUi;

        if (!ui || !state) {
            return;
        }

        const slot = state.yourSlot;
        const pilot = (state.pilots || []).find((item) => item.slot === slot);
        const ownPlane = (state.planes || []).find(
            (item) => item.slot === slot && item.alive && !item.abandoned);
        const kind = ownPlane?.kind || pilot?.kind || "biplane";

        if (ui.container.dataset.kind !== kind) {
            ui.container.dataset.kind = kind;
            window.myakControlLayout?.applyGame(ui.container);
        }

        let mode = "eject";
        let label = t("Покинуть аппарат");

        if (pilot && pilot.state !== "inplane") {
            const canReenter = (state.planes || []).some((plane) =>
                plane.slot === slot
                && plane.alive
                && plane.abandoned
                && Math.hypot(plane.x - pilot.x, plane.y - pilot.y) < 90);

            if (canReenter) {
                mode = "reenter";
                label = t("Вернуться в аппарат");
            } else if (pilot.state === "parachuting") {
                mode = "close";
                label = t("Сложить парашют");
            } else if (pilot.parachuteBroken) {
                mode = "disabled";
                label = t("Купол повреждён");
            } else {
                mode = "open";
                label = t("Раскрыть парашют");
            }
        }

        const modeKey = `${mode}|${kind}`;

        if (game.touchMode !== modeKey && ui.context) {
            ui.context.dataset.touchState = mode;
            ui.context.className = `touch-button touch-context touch-action-${mode}`;
            ui.context.setAttribute("aria-label", label);
            game.touchMode = modeKey;
        }

        if (ui.reload) {
            const reloading = kind === "biplane"
                && !!ownPlane
                && ownPlane.reload > 0
                && ownPlane.reloadDuration > 0;
            const loaded = kind === "biplane"
                && !!ownPlane
                && ownPlane.ammo > 0
                && !reloading;
            const progress = reloading
                ? Math.max(0, Math.min(1, 1 - (ownPlane.reload / ownPlane.reloadDuration)))
                : 0;

            ui.reload.style.display = kind === "biplane" && ownPlane ? "flex" : "none";
            ui.reload.classList.toggle("touch-reload-empty", !loaded);
            ui.reload.style.setProperty("--reload-progress", `${(progress * 100).toFixed(1)}%`);
            ui.reload.setAttribute(
                "aria-label",
                loaded ? `${t("Перезарядка, патронов")} ${ownPlane.ammo}` : t("Магазин пуст"));
        }

        if (ui.arrow && kind === "pterodactyl" && ownPlane) {
            const angle = game.touch.aimActive
                ? Math.atan2(game.touch.aimY - ownPlane.y, game.touch.aimX - ownPlane.x)
                : (ownPlane.angle || 0);
            const degrees = Math.round((angle * 180) / Math.PI);
            const power = Math.max(0, Math.min(1, ownPlane.charge || 0));
            const powerKey = Math.round(power * 100);

            if (game.touchAngle !== degrees) {
                ui.arrow.style.setProperty("--throw-angle", `${degrees}deg`);
                game.touchAngle = degrees;
            }

            if (game.touchPower !== powerKey) {
                ui.arrow.style.setProperty("--throw-power", String(power));
                game.touchPower = powerKey;
            }
        }
    }

    function attachInput(game) {
        const canvas = game.canvas;

        const onKeyDown = (event) => {
            if (["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Space"].includes(event.code)) {
                event.preventDefault();
            }

            if (event.code === "Escape") {
                event.preventDefault();

                if (!event.repeat) {
                    game.dotNetRef.invokeMethodAsync("TogglePause");
                }

                return;
            }

            if (event.code === "KeyR" && !event.repeat) {
                game.reloadPressed = true;
            }

            if (event.code === "KeyE" && !event.repeat) {
                game.ejectPressed = true;
            }

            if (event.code === "Space" && !event.repeat) {
                game.parachutePressed = true;
            }

            game.keys.add(event.code);
        };

        const onKeyUp = (event) => {
            game.keys.delete(event.code);
        };

        const onBlur = () => {
            game.keys.clear();
            game.mouse.down = false;
            resetTouchInput(game);
        };

        const onPointerMove = (event) => {
            updatePointer(game, event);
            game.mouse.aimed = true;
        };

        const onPointerDown = (event) => {
            if (event.button !== 0) {
                return;
            }

            event.preventDefault();
            updatePointer(game, event);
            game.mouse.aimed = true;
            game.mouse.down = true;
            canvas.setPointerCapture?.(event.pointerId);
        };

        const onPointerUp = (event) => {
            if (event.button !== 0) {
                return;
            }

            game.mouse.down = false;
            canvas.releasePointerCapture?.(event.pointerId);
        };

        const onPointerCancel = () => {
            game.mouse.down = false;
        };

        const onContextMenu = (event) => {
            event.preventDefault();
        };

        const onResize = () => {
            resize(game);
        };

        window.addEventListener("keydown", onKeyDown);
        window.addEventListener("keyup", onKeyUp);
        window.addEventListener("blur", onBlur);
        window.addEventListener("resize", onResize);
        canvas.addEventListener("pointermove", onPointerMove);
        canvas.addEventListener("pointerdown", onPointerDown);
        canvas.addEventListener("pointerup", onPointerUp);
        canvas.addEventListener("pointercancel", onPointerCancel);
        canvas.addEventListener("contextmenu", onContextMenu);

        game.handlers = {
            onKeyDown,
            onKeyUp,
            onBlur,
            onPointerMove,
            onPointerDown,
            onPointerUp,
            onPointerCancel,
            onContextMenu,
            onResize
        };
    }

    function detachInput(game) {
        const canvas = game.canvas;
        const handler = game.handlers;

        if (!handler) {
            return;
        }

        window.removeEventListener("keydown", handler.onKeyDown);
        window.removeEventListener("keyup", handler.onKeyUp);
        window.removeEventListener("blur", handler.onBlur);
        window.removeEventListener("resize", handler.onResize);
        canvas.removeEventListener("pointermove", handler.onPointerMove);
        canvas.removeEventListener("pointerdown", handler.onPointerDown);
        canvas.removeEventListener("pointerup", handler.onPointerUp);
        canvas.removeEventListener("pointercancel", handler.onPointerCancel);
        canvas.removeEventListener("contextmenu", handler.onContextMenu);
    }

    function start(dotNetRef, canvasId, uiStrings, session) {
        stop(canvasId);
        strings = uiStrings || {};
        const teamColors = configureTeamColors(session?.teamColor, session?.teamColors);
        ensureAtlas();

        const canvas = document.getElementById(canvasId);
        if (!canvas) {
            console.error(`MyaKBiplane: canvas '${canvasId}' not found`);
            return;
        }

        const game = {
            dotNetRef,
            canvas,
            ctx: canvas.getContext("2d"),
            keys: new Set(),
            mouse: { worldX: 800, worldY: 450, down: false, aimed: false },
            touch: {
                moveX: 0,
                moveY: 0,
                moveActive: false,
                aimX: 0,
                aimY: 0,
                aimActive: false,
                fire: false,
                thrust: 0,
                gasLocked: false,
                lastGasTapAt: 0
            },
            biplaneControl: readBiplaneControl(),
            teamColors,
            view: { worldWidth: 1600, worldHeight: 900, scale: 1, offsetX: 0, offsetY: 0 },
            cssWidth: 1,
            cssHeight: 1,
            running: true,
            reloadPressed: false,
            ejectPressed: false,
            parachutePressed: false,
            abilityPressed: false,
            lastTimestamp: 0,
            particles: [],
            rafId: 0,
            touchUi: null,
            resultPlayed: false,
            finishedEventsProcessed: false,
            handlers: {}
        };

        games.set(canvasId, game);
        resize(game);
        attachInput(game);
        attachTouchControls(game);
        game.rafId = window.requestAnimationFrame((timestamp) => frame(game, timestamp));
    }

    function stop(canvasId) {
        const game = games.get(canvasId);
        if (!game) {
            return;
        }

        game.running = false;
        window.cancelAnimationFrame(game.rafId);
        detachInput(game);
        game.detachTouchControls?.();
        games.delete(canvasId);
    }

    // Гость узнаёт цвет хозяина только после входа в комнату, поэтому цвет
    // можно обновить уже запущенному бою.
    function setTeamColors(canvasId, teamColor, presets) {
        const colors = configureTeamColors(teamColor, presets);

        for (const game of games.values()) {
            game.teamColors = colors;
        }

        return colors;
    }

    async function copyText(text) {
        if (!text) {
            return;
        }

        try {
            if (navigator.clipboard?.writeText) {
                await navigator.clipboard.writeText(text);
                return;
            }
        } catch (error) {
            console.warn("MyaKBiplane: clipboard unavailable", error);
        }

        const area = document.createElement("textarea");
        area.value = text;
        area.style.position = "fixed";
        area.style.opacity = "0";
        document.body.appendChild(area);
        area.select();
        document.execCommand("copy");
        document.body.removeChild(area);
    }

    // Спецификации для tools/model-bake.html: процедурные модели запекаются
    // в PNG-атлас, который затем читает atlas.js. Это только инструмент
    // разработчика; сама игра всегда ходит через атлас.
    const bakeSpecs = {
        biplane: {
            width: 192,
            height: 128,
            anchor: { x: 96, y: 64 },
            smooth: true,
            states: [
                { name: "flying", frames: 8, fps: 32, draw: (ctx, p, t) => drawBiplaneModel(ctx, p, t, false) },
                { name: "abandoned", frames: 8, fps: 32, draw: (ctx, p, t) => drawBiplaneModel(ctx, p, t, true) }
            ]
        },
        pterodactyl: {
            width: 192,
            height: 160,
            anchor: { x: 96, y: 80 },
            smooth: true,
            states: [
                { name: "flying", frames: 10, fps: 25, draw: (ctx, p, t) => drawPterodactylModel(ctx, p, t, false) },
                { name: "abandoned", frames: 10, fps: 25, draw: (ctx, p, t) => drawPterodactylModel(ctx, p, t, true) }
            ]
        },
        "pilot-pterodactyl": {
            width: 128,
            height: 128,
            anchor: { x: 64, y: 80 },
            smooth: true,
            states: [
                { name: "falling", frames: 10, fps: 14, draw: (ctx, p, t) => drawEjectedNative(ctx, p, t, false, false) },
                { name: "parachuting", frames: 10, fps: 12, draw: (ctx, p, t) => drawEjectedNative(ctx, p, t, true, false) },
                { name: "onground", frames: 12, fps: 12, draw: (ctx, p, t) => drawEjectedNative(ctx, p, t, false, true) }
            ]
        }
    };

    // Атлас-мастер печётся служебными цветами, а не цветами команды:
    // так один PNG подходит для любого цвета из настроек комнаты.
    const keyPalette = {
        body: "#ff0000",
        hide: "#ff00ff",
        accent: "#00ff00",
        ink: "#0000ff"
    };

    const keyTint = {
        "#ff0000": "body",
        "#ff00ff": "hide",
        "#00ff00": "accent",
        "#0000ff": "ink"
    };

    function bakeModelAtlas(kind) {
        const spec = bakeSpecs[kind];

        if (!spec) {
            return null;
        }

        const columns = spec.columns || 4;
        const total = spec.states.reduce((sum, state) => sum + state.frames, 0);
        const rows = Math.ceil(total / columns);
        const width = spec.width * columns;
        const height = spec.height * rows;
        const frames = [];
        const animations = {};
        let index = 0;

        for (const state of spec.states) {
            const indices = [];

            for (let i = 0; i < state.frames; i += 1) {
                frames.push({
                    x: (index % columns) * spec.width,
                    y: Math.floor(index / columns) * spec.height,
                    w: spec.width,
                    h: spec.height
                });
                indices.push(index);
                index += 1;
            }

            animations[state.name] = { frames: indices, fps: state.fps };

            if (state.loop === false) {
                animations[state.name].loop = false;
            }

            if (state.anchor) {
                animations[state.name].anchor = state.anchor;
            }
        }

        const canvas = document.createElement("canvas");
        canvas.width = width;
        canvas.height = height;
        const ctx = canvas.getContext("2d");
        let position = 0;

        for (const state of spec.states) {
            for (let i = 0; i < state.frames; i += 1) {
                const x = (position % columns) * spec.width;
                const y = Math.floor(position / columns) * spec.height;

                ctx.save();
                ctx.translate(x + spec.anchor.x, y + spec.anchor.y);
                state.draw(ctx, keyPalette, i / state.fps);
                ctx.restore();
                position += 1;
            }
        }

        return {
            meta: {
                id: kind,
                image: `${kind}.png`,
                tint: keyTint,
                anchor: spec.anchor,
                smooth: spec.smooth !== false,
                frames,
                animations
            },
            image: canvas.toDataURL("image/png")
        };
    }

    window.myakBiplane = {
        start,
        stop,
        copyText,
        setTeamColors,
        bakeModelAtlas,
        getState: (canvasId) => {
            const game = games.get(canvasId);
            return game && game.state ? game.state : null;
        }
    };
})();
