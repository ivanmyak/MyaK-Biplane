/*
 * Раскладка сенсорного управления: хранение, применение в игре и редактор.
 * Координаты объектов нормализованы (0..1) относительно игрового окна, поэтому
 * раскладка одинаково работает на разных экранах.
 */
(() => {
    "use strict";

    const storageKey = "myakControlLayout";
    const scaleMin = 0.6;
    const scaleMax = 1.8;
    const positionMin = 0.02;
    const positionMax = 0.98;

    // Раскладка экранных кнопок нужна только там, где есть сенсорный ввод.
    function isTouchDevice() {
        return !!window.matchMedia?.("(pointer: coarse)").matches;
    }

    // Значения сняты со старой CSS-раскладки (кластер в правом верхнем углу,
    // --touch-size = 14.3vmin, отступы 3.4rem/0.75rem) для ландшафтного
    // телефона ~844x390, чтобы «Сброс» возвращал привычное расположение.
    const defaultPresets = {
        "biplane-modern": {
            kind: "biplane",
            control: "modern",
            objects: {
                move: { type: "zone", x: 0.23, y: 0.64, w: 0.46, h: 0.72, scale: 1 },
                context: { type: "button", x: 0.88, y: 0.211, scale: 1 },
                reload: { type: "button", x: 0.8, y: 0.184, scale: 1 },
                fire: { type: "button", x: 0.807, y: 0.369, scale: 1 },
                ability: { type: "button", x: 0.953, y: 0.369, scale: 1 }
            }
        },
        "biplane-classic": {
            kind: "biplane",
            control: "classic",
            objects: {
                steer: { type: "zone", x: 0.23, y: 0.64, w: 0.46, h: 0.72, scale: 1 },
                context: { type: "button", x: 0.88, y: 0.211, scale: 1 },
                reload: { type: "button", x: 0.8, y: 0.184, scale: 1 },
                fire: { type: "button", x: 0.807, y: 0.369, scale: 1 },
                gas: { type: "button", x: 0.88, y: 0.526, scale: 1 },
                ability: { type: "button", x: 0.953, y: 0.369, scale: 1 }
            }
        },
        "pterodactyl": {
            kind: "pterodactyl",
            control: "modern",
            objects: {
                move: { type: "zone", x: 0.23, y: 0.64, w: 0.46, h: 0.72, scale: 1 },
                throw: { type: "zone", x: 0.79, y: 0.66, w: 0.42, h: 0.68, scale: 1 },
                context: { type: "button", x: 0.88, y: 0.211, scale: 1 },
                ability: { type: "button", x: 0.88, y: 0.369, scale: 1 }
            }
        }
    };

    function clone(value) {
        return JSON.parse(JSON.stringify(value));
    }

    function clamp(value, min, max) {
        return Math.min(max, Math.max(min, value));
    }

    function toNumber(value, fallback) {
        const number = Number(value);
        return Number.isFinite(number) ? number : fallback;
    }

    function sanitizeItem(value, fallback) {
        const source = value && typeof value === "object" ? value : {};
        const item = {
            type: fallback.type,
            x: clamp(toNumber(source.x, fallback.x), positionMin, positionMax),
            y: clamp(toNumber(source.y, fallback.y), positionMin, positionMax),
            scale: clamp(toNumber(source.scale, fallback.scale), scaleMin, scaleMax)
        };

        if (fallback.type === "zone") {
            item.w = fallback.w;
            item.h = fallback.h;
        }

        return item;
    }

    function buildPreset(preset, storedObjects) {
        const defaults = defaultPresets[preset] || defaultPresets["biplane-modern"];
        const stored = storedObjects && typeof storedObjects === "object" ? storedObjects : {};
        const objects = {};

        for (const [key, fallback] of Object.entries(defaults.objects)) {
            objects[key] = sanitizeItem(stored[key], fallback);
        }

        return { kind: defaults.kind, control: defaults.control, objects };
    }

    function readAll() {
        try {
            const value = JSON.parse(localStorage.getItem(storageKey) || "{}");
            return value && typeof value === "object" ? value : {};
        } catch (error) {
            return {};
        }
    }

    function readPreset(preset) {
        const all = readAll();
        const stored = all?.[preset]?.objects;
        return buildPreset(preset, stored);
    }

    function savePreset(preset, layout) {
        const all = readAll();
        all[preset] = { objects: clone(layout.objects) };

        try {
            localStorage.setItem(storageKey, JSON.stringify(all));
        } catch (error) {
            // Без хранилища раскладка действует только в текущей сессии.
        }
    }

    function presetFor(container) {
        if (container.dataset.kind === "pterodactyl") {
            return "pterodactyl";
        }

        return container.dataset.biplaneControl === "classic"
            ? "biplane-classic"
            : "biplane-modern";
    }

    function applyItem(element, item) {
        if (item.type === "zone") {
            const width = item.w * item.scale;
            const height = item.h * item.scale;
            element.style.left = `${(item.x - width / 2) * 100}%`;
            element.style.top = `${(item.y - height / 2) * 100}%`;
            element.style.width = `${width * 100}%`;
            element.style.height = `${height * 100}%`;
            element.style.right = "auto";
            element.style.bottom = "auto";
            element.style.setProperty("--touch-stick-scale", item.scale);
            return;
        }

        element.style.left = `${item.x * 100}%`;
        element.style.top = `${item.y * 100}%`;
        element.style.right = "auto";
        element.style.bottom = "auto";
        element.style.setProperty("--layout-scale", item.scale);
    }

    function updateActionZone(container, layout) {
        const zone = container.querySelector(".touch-action-zone");

        if (!zone || container.dataset.kind !== "pterodactyl") {
            return;
        }

        const context = layout.objects.context;
        const ability = layout.objects.ability;

        if (!context || !ability) {
            return;
        }

        zone.style.left = `${((context.x + ability.x) / 2) * 100}%`;
        zone.style.top = `${((context.y + ability.y) / 2) * 100}%`;
        zone.style.right = "auto";
        zone.style.bottom = "auto";
        zone.style.width =
            `calc(${Math.abs(context.x - ability.x) * 100}% + var(--touch-size) * 1.85)`;
        zone.style.height =
            `calc(${Math.abs(context.y - ability.y) * 100}% + var(--touch-size) * 2.2)`;
        zone.style.transform = "translate(-50%, -50%)";
    }

    function applyLayout(container, preset, layout) {
        container.dataset.layoutPreset = preset;

        for (const [key, item] of Object.entries(layout.objects)) {
            const element = container.querySelector(`[data-layout-key="${key}"]`);

            if (element) {
                applyItem(element, item);
            }
        }

        updateActionZone(container, layout);
    }

    function applyGame(container) {
        if (!container) {
            return;
        }

        const preset = presetFor(container);
        applyLayout(container, preset, readPreset(preset));
    }

    // --- Редактор раскладки -------------------------------------------------

    let editor = null;

    function initEditor(stageOrId, preset) {
        disposeEditor();

        const stage = typeof stageOrId === "string"
            ? document.getElementById(stageOrId)
            : stageOrId;
        const container = stage?.querySelector(".touch-controls");
        const ui = stage?.querySelector(".layout-editor-ui");

        if (!stage || !container || !ui) {
            return;
        }

        const layout = readPreset(preset);
        applyLayout(container, preset, layout);

        const editLabel = stage.dataset.labelEdit || "Изменить";
        const doneLabel = stage.dataset.labelDone || "Готово";
        const applyLabel = stage.dataset.labelApply || "Применить";

        ui.innerHTML = `
            <div class="layout-outline" hidden></div>
            <span class="layout-handle layout-handle-nw" data-handle="nw" hidden></span>
            <span class="layout-handle layout-handle-ne" data-handle="ne" hidden></span>
            <span class="layout-handle layout-handle-sw" data-handle="sw" hidden></span>
            <span class="layout-handle layout-handle-se" data-handle="se" hidden></span>
            <div class="layout-object-bar" hidden>
                <span class="layout-object-name"></span>
                <button type="button" class="layout-bar-button layout-bar-edit"></button>
                <button type="button" class="layout-bar-button layout-bar-apply"></button>
            </div>`;

        const state = {
            stage,
            container,
            preset,
            layout,
            ui,
            outline: ui.querySelector(".layout-outline"),
            handles: [...ui.querySelectorAll(".layout-handle")],
            bar: ui.querySelector(".layout-object-bar"),
            name: ui.querySelector(".layout-object-name"),
            editButton: ui.querySelector(".layout-bar-edit"),
            applyButton: ui.querySelector(".layout-bar-apply"),
            selectedKey: null,
            mode: "move",
            dirty: false,
            drag: null,
            temporaryCleanup: null
        };

        state.editButton.textContent = editLabel;
        state.applyButton.textContent = applyLabel;
        state.editButton.dataset.editLabel = editLabel;
        state.editButton.dataset.doneLabel = doneLabel;
        state.applyButton.dataset.applyLabel = applyLabel;

        const onContainerDown = (event) => {
            const element = event.target.closest?.("[data-layout-key]");

            if (!element || !container.contains(element)) {
                return;
            }

            if (state.selectedKey !== element.dataset.layoutKey) {
                select(state, element.dataset.layoutKey);
            }

            if (state.mode !== "move") {
                return;
            }

            event.preventDefault();
            startDrag(state, event);
        };

        const onStageDown = (event) => {
            if (event.target.closest?.("[data-layout-key], .layout-editor-ui")) {
                return;
            }

            deselect(state);
        };

        const onHandleDown = (event) => {
            const handle = event.target.closest?.("[data-handle]");

            if (!handle || state.mode !== "resize") {
                return;
            }

            event.preventDefault();
            event.stopPropagation();
            startResize(state, event);
        };

        const onEditClick = () => {
            state.mode = state.mode === "resize" ? "move" : "resize";
            updateOverlay(state);
        };

        const onApplyClick = () => {
            savePreset(state.preset, state.layout);
            state.dirty = false;
            deselect(state);
        };

        // Пропорции сцены повторяют текущее окно: на телефоне превью тоже
        // вертикальное, поэтому позиции кнопок совпадают с боем.
        const applyAspect = () => {
            const ratio = Math.min(
                1.8,
                Math.max(0.55, window.innerWidth / Math.max(1, window.innerHeight)));
            stage.style.setProperty("--layout-aspect", ratio.toFixed(3));
        };

        const onResize = () => {
            applyAspect();
            updateOverlay(state);
        };

        applyAspect();

        state.editButton.addEventListener("click", onEditClick);
        state.applyButton.addEventListener("click", onApplyClick);
        container.addEventListener("pointerdown", onContainerDown);
        stage.addEventListener("pointerdown", onStageDown);
        ui.addEventListener("pointerdown", onHandleDown);
        window.addEventListener("resize", onResize);

        state.cleanup = () => {
            state.editButton.removeEventListener("click", onEditClick);
            state.applyButton.removeEventListener("click", onApplyClick);
            container.removeEventListener("pointerdown", onContainerDown);
            stage.removeEventListener("pointerdown", onStageDown);
            ui.removeEventListener("pointerdown", onHandleDown);
            window.removeEventListener("resize", onResize);
            state.temporaryCleanup?.();
        };

        editor = state;
    }

    function select(state, key) {
        const element = state.container.querySelector(`[data-layout-key="${key}"]`);

        if (!element || element.offsetParent === null) {
            return;
        }

        state.selectedKey = key;
        state.mode = "move";
        state.dirty = false;
        state.name.textContent = element.getAttribute("aria-label") || key;
        updateOverlay(state);
    }

    function deselect(state) {
        state.selectedKey = null;
        state.mode = "move";
        state.dirty = false;
        state.outline.hidden = true;
        state.bar.hidden = true;
        state.handles.forEach((handle) => {
            handle.hidden = true;
        });
    }

    function updateOverlay(state) {
        const element = state.selectedKey
            ? state.container.querySelector(`[data-layout-key="${state.selectedKey}"]`)
            : null;

        if (!element || element.offsetParent === null) {
            deselect(state);
            return;
        }

        const stageRect = state.stage.getBoundingClientRect();
        const rect = element.getBoundingClientRect();
        const left = rect.left - stageRect.left;
        const top = rect.top - stageRect.top;
        const width = rect.width;
        const height = rect.height;

        state.outline.hidden = false;
        state.outline.style.left = `${left}px`;
        state.outline.style.top = `${top}px`;
        state.outline.style.width = `${width}px`;
        state.outline.style.height = `${height}px`;

        state.handles.forEach((handle) => {
            handle.hidden = state.mode !== "resize";

            switch (handle.dataset.handle) {
                case "nw":
                    handle.style.left = `${left}px`;
                    handle.style.top = `${top}px`;
                    break;
                case "ne":
                    handle.style.left = `${left + width}px`;
                    handle.style.top = `${top}px`;
                    break;
                case "sw":
                    handle.style.left = `${left}px`;
                    handle.style.top = `${top + height}px`;
                    break;
                default:
                    handle.style.left = `${left + width}px`;
                    handle.style.top = `${top + height}px`;
                    break;
            }
        });

        state.bar.hidden = false;
        state.editButton.textContent = state.mode === "resize"
            ? state.editButton.dataset.doneLabel
            : state.editButton.dataset.editLabel;
        state.applyButton.disabled = !state.dirty;

        const barWidth = state.bar.offsetWidth || 180;
        const barLeft = clamp(
            left + width / 2 - barWidth / 2,
            6,
            Math.max(6, stageRect.width - barWidth - 6));
        const barTop = top > 52 ? top - 46 : top + height + 8;

        state.bar.style.left = `${barLeft}px`;
        state.bar.style.top = `${barTop}px`;
    }

    function startDrag(state, event) {
        const key = state.selectedKey;
        const element = state.container.querySelector(`[data-layout-key="${key}"]`);
        const item = state.layout.objects[key];

        if (!element || !item) {
            return;
        }

        state.drag = {
            pointerId: event.pointerId,
            startX: event.clientX,
            startY: event.clientY,
            startItemX: item.x,
            startItemY: item.y,
            rect: state.stage.getBoundingClientRect()
        };

        const onMove = (moveEvent) => {
            if (!state.drag || moveEvent.pointerId !== state.drag.pointerId) {
                return;
            }

            const dx = (moveEvent.clientX - state.drag.startX) / state.drag.rect.width;
            const dy = (moveEvent.clientY - state.drag.startY) / state.drag.rect.height;
            item.x = clamp(state.drag.startItemX + dx, positionMin, positionMax);
            item.y = clamp(state.drag.startItemY + dy, positionMin, positionMax);
            state.dirty = true;
            applyItem(element, item);
            updateActionZone(state.container, state.layout);
            updateOverlay(state);
        };

        const onUp = (upEvent) => {
            if (!state.drag || upEvent.pointerId !== state.drag.pointerId) {
                return;
            }

            state.temporaryCleanup?.();
            state.temporaryCleanup = null;
            state.drag = null;

            if (state.dirty) {
                savePreset(state.preset, state.layout);
            }
        };

        state.temporaryCleanup?.();
        state.temporaryCleanup = () => {
            window.removeEventListener("pointermove", onMove, true);
            window.removeEventListener("pointerup", onUp, true);
            window.removeEventListener("pointercancel", onUp, true);
        };
        window.addEventListener("pointermove", onMove, true);
        window.addEventListener("pointerup", onUp, true);
        window.addEventListener("pointercancel", onUp, true);
    }

    function startResize(state, event) {
        const key = state.selectedKey;
        const element = state.container.querySelector(`[data-layout-key="${key}"]`);
        const item = state.layout.objects[key];

        if (!element || !item) {
            return;
        }

        const rect = element.getBoundingClientRect();
        const centerX = rect.left + rect.width / 2;
        const centerY = rect.top + rect.height / 2;
        const startDistance = Math.max(
            1,
            Math.hypot(event.clientX - centerX, event.clientY - centerY));

        const onMove = (moveEvent) => {
            if (!state.drag || moveEvent.pointerId !== state.drag.pointerId) {
                return;
            }

            const distance = Math.hypot(
                moveEvent.clientX - centerX,
                moveEvent.clientY - centerY);
            item.scale = clamp(
                state.drag.startScale * (distance / startDistance),
                scaleMin,
                scaleMax);
            state.dirty = true;
            applyItem(element, item);
            updateActionZone(state.container, state.layout);
            updateOverlay(state);
        };

        const onUp = (upEvent) => {
            if (!state.drag || upEvent.pointerId !== state.drag.pointerId) {
                return;
            }

            state.temporaryCleanup?.();
            state.temporaryCleanup = null;
            state.drag = null;

            if (state.dirty) {
                savePreset(state.preset, state.layout);
            }
        };

        state.drag = {
            pointerId: event.pointerId,
            startScale: item.scale
        };
        state.temporaryCleanup?.();
        state.temporaryCleanup = () => {
            window.removeEventListener("pointermove", onMove, true);
            window.removeEventListener("pointerup", onUp, true);
            window.removeEventListener("pointercancel", onUp, true);
        };
        window.addEventListener("pointermove", onMove, true);
        window.addEventListener("pointerup", onUp, true);
        window.addEventListener("pointercancel", onUp, true);
    }

    function resetEditor(preset) {
        const layout = buildPreset(preset, {});
        savePreset(preset, layout);

        if (!editor || editor.preset !== preset) {
            return layout;
        }

        editor.layout = layout;
        editor.selectedKey = null;
        editor.mode = "move";
        editor.dirty = false;
        applyLayout(editor.container, preset, layout);
        deselect(editor);
        return layout;
    }

    function disposeEditor() {
        if (!editor) {
            return;
        }

        editor.cleanup?.();
        editor.ui.innerHTML = "";
        editor = null;
    }

    window.myakControlLayout = {
        isTouchDevice,
        readPreset,
        savePreset,
        applyGame,
        initEditor,
        resetEditor,
        disposeEditor,
        defaults: defaultPresets
    };
})();
