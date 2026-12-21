"use strict";
(() => {
    const reduced = matchMedia("(prefers-reduced-motion: reduce)");
    const replay = document.querySelector(".wiki-podium-replay");
    const canvas = document.createElement("canvas");
    const ctx = canvas.getContext("2d");
    if (!ctx) return;
    canvas.className = "wiki-confetti";
    canvas.setAttribute("aria-hidden", "true");
    const medal = getComputedStyle(document.querySelector(".wiki-current-podium")).getPropertyValue("--medal").trim();
    const colors = [medal, "#ffbd00", "#ff386e", "#00c896", "#268aff", "#a855f7", "#ff681f"];
    const random = Math.random;
    const count = Math.min(900, Math.max(440, innerWidth));
    const pieces = Array.from({ length: count }, (_, i) => ({
        side: i % 3 - 1,
        start: random() * 1.9,
        x: random(),
        speed: 0.7 + random() * 0.8,
        spin: 4 + random() * 9,
        color: colors[i % colors.length]
    }));
    const fireworks = [0.22, 0.76, 0.49, 0.13, 0.87, 0.38, 0.66].map((x, i) => ({
        x, y: 0.14 + random() * 0.32, start: i * 0.45, color: colors[i],
        sparks: Array.from({ length: 64 }, (_, j) => {
            const angle = j * Math.PI / 32;
            const radius = (j % 2 ? 0.6 : 1) * (0.85 + random() * 0.3);
            return { dx: Math.cos(angle) * radius, dy: Math.sin(angle) * radius };
        })
    }));

    let start, frame;
    function play() {
        if (reduced.matches) return;
        cancelAnimationFrame(frame);
        start = performance.now();
        document.body.append(canvas);
        frame = requestAnimationFrame(draw);
    }
    function draw(now) {
        const time = (now - start) / 1000;
        if (time >= 5 || reduced.matches) {
            canvas.remove();
            return;
        }
        const w = canvas.clientWidth, h = canvas.clientHeight;
        if (canvas.width !== w || canvas.height !== h) {
            canvas.width = w;
            canvas.height = h;
        }
        ctx.clearRect(0, 0, w, h);
        ctx.globalAlpha = Math.min(1, 5 - time);
        for (const p of pieces) {
            const t = time - p.start;
            if (t < 0) continue;
            // Lançadores laterais em arco e chuva vertical no centro.
            const x = p.side ? (p.side + 1) / 2 - p.side * p.x * (1 - Math.exp(-t)) : p.x;
            const y = p.side ? 0.86 - p.speed * t + 0.56 * t * t : -0.03 + 0.32 * p.speed * t;
            if (y < -0.05 || y > 1.05) continue;
            const a = t * p.spin;
            ctx.setTransform(Math.cos(a), Math.sin(a), -Math.sin(a), Math.cos(a), x * w + 14 * Math.sin(a / 2), y * h);
            ctx.fillStyle = p.color;
            ctx.fillRect(-3, -5, 6 * Math.cos(a * 1.3), 11);
        }
        ctx.resetTransform();
        ctx.lineWidth = 2.5;
        ctx.lineCap = "round";
        for (const fire of fireworks) {
            const t = time - fire.start;
            if (t < 0 || t >= 1.5) continue;
            const x = fire.x * w, y = fire.y * h;
            ctx.strokeStyle = fire.color;
            ctx.globalAlpha = Math.min(1, 1.5 - t);
            ctx.beginPath();
            if (t < 0.5) {
                const top = y + (h - y) * (1 - 2 * t) ** 2;
                ctx.moveTo(x, top + 42);
                ctx.lineTo(x, top);
            } else {
                const age = t - 0.5;
                const radius = Math.min(w, h) * 0.24 * (1 - (1 - age) ** 3);
                const drop = 80 * age * age;
                for (const { dx, dy } of fire.sparks) {
                    ctx.moveTo(x + dx * radius * 0.86, y + dy * radius * 0.86 + drop * 0.8);
                    ctx.lineTo(x + dx * radius, y + dy * radius + drop);
                }
            }
            ctx.stroke();
        }
        frame = requestAnimationFrame(draw);
    }
    replay.hidden = reduced.matches;
    reduced.addEventListener("change", () => { replay.hidden = reduced.matches; });
    replay.addEventListener("click", play);
    play();
})();
