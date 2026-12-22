const profile = document.querySelector(".raiox-profile");
const controls = profile.querySelector("[data-raiox-switch]");
const buttons = controls.querySelectorAll("button");
const charts = profile.querySelectorAll("[data-raiox-chart]");

function showMetric(metric) {
    charts.forEach(chart => { chart.hidden = chart.dataset.raioxChart !== metric; });
    buttons.forEach(button => button.setAttribute("aria-pressed", String(button.dataset.raioxMetric === metric)));
}

buttons.forEach(button => button.addEventListener("click", () => showMetric(button.dataset.raioxMetric)));

if ("IntersectionObserver" in window) {
    const observer = new IntersectionObserver(entries => {
        entries.forEach(({ target, isIntersecting }) => {
            if (!isIntersecting) return;
            target.classList.remove("raiox-pending");
            observer.unobserve(target);
        });
    }, { rootMargin: "0px 0px -7% 0px" });

    profile.querySelectorAll(".raiox-metrics > div, .raiox-panel, [data-raiox-reveal]").forEach(item => {
        if (item.getBoundingClientRect().top >= window.innerHeight)
            item.classList.add("raiox-pending");
        observer.observe(item);
    });
}

showMetric("goals");
controls.hidden = false;
