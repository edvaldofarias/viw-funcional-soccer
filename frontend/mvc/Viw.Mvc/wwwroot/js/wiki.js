(() => {
    const root = document.documentElement;
    const system = matchMedia("(prefers-color-scheme: dark)");
    const settings = { text: "standard", width: "standard", color: "auto" };
    const key = "viw.wiki.appearance";
    let storageWarning = "";

    function apply() {
        root.dataset.wikiText = settings.text;
        root.dataset.wikiWidth = settings.width;
        root.dataset.bsTheme = settings.color === "auto" ? (system.matches ? "dark" : "light") : settings.color;
        window.dispatchEvent(new Event("wiki-appearance"));
    }

    try {
        const saved = JSON.parse(localStorage.getItem(key));
        if (saved) {
            if (["small", "standard", "large"].includes(saved.text)) settings.text = saved.text;
            if (["standard", "wide"].includes(saved.width)) settings.width = saved.width;
            if (["auto", "light", "dark"].includes(saved.color)) settings.color = saved.color;
        }
    } catch {
        storageWarning = "Não foi possível ler as preferências neste navegador.";
    }
    apply();
    system.addEventListener("change", () => { if (settings.color === "auto") apply(); });

    document.addEventListener("DOMContentLoaded", () => {
        const panel = document.querySelector(".wiki-appearance");
        if (!panel) return;
        panel.open = !!panel.closest(".wiki-rail") && matchMedia("(min-width: 1101px)").matches;
        const status = panel.querySelector('[role="status"]');
        status.textContent = storageWarning;
        for (const input of panel.querySelectorAll("input")) {
            input.checked = settings[input.name] === input.value;
            input.addEventListener("change", () => {
                settings[input.name] = input.value;
                apply();
                try {
                    localStorage.setItem(key, JSON.stringify(settings));
                    status.textContent = "";
                } catch {
                    status.textContent = "Não foi possível salvar as preferências neste navegador.";
                }
            });
        }

        const chart = document.querySelector(".wiki-performance");
        if (!chart) return;
        const select = chart.querySelector("select");
        const rows = Array.from(chart.querySelectorAll("li"));
        function updateChart() {
            chart.dataset.metric = select.value;
            const values = rows.map(row => row.dataset[select.value]);
            const max = Math.max(1, ...values.map(value => Number(value || 0)));
            rows.forEach((row, index) => {
                const bar = row.querySelector("progress");
                bar.max = max;
                bar.value = Number(values[index] || 0);
                row.querySelector("strong").textContent = values[index] || "—";
            });
        }
        select.addEventListener("change", updateChart);
        updateChart();
    });
})();
