/*
 * Небольшие UI-утилиты: фокус кнопок меню и определение ориентации.
 * Работают и в Telegram Mini App, и в обычном браузере.
 */
(() => {
    "use strict";

    window.myakUi = {
        isPortrait: () => window.innerHeight > window.innerWidth,
        focus: (id) => {
            const element = typeof id === "string" ? document.getElementById(id) : id;
            element?.focus?.();
        }
    };
})();
