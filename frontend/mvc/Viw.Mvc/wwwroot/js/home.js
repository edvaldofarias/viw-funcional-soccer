(() => {
  const reduced = matchMedia("(prefers-reduced-motion: reduce)");
  const gallery = document.querySelector(".instagram-grid");
  const controls = document.querySelector(".photo-controls");
  const [previous, next] = controls?.querySelectorAll("button") ?? [];
  const count = controls?.querySelector("span");

  function updateGallery() {
    const end = gallery.scrollWidth - gallery.clientWidth;
    controls.hidden = end < 2;
    previous.disabled = gallery.scrollLeft < 1;
    next.disabled = gallery.scrollLeft >= end - 1;
    const bounds = gallery.getBoundingClientRect();
    const cards = Array.from(gallery.children, card => card.getBoundingClientRect());
    const first = cards.findIndex(card => card.right > bounds.left + 1) + 1;
    const last = cards.filter(card => card.left < bounds.right - 1).length;
    const label = `${first === last ? first : `${first}–${last}`} / ${cards.length}`;
    if (count.textContent !== label) count.textContent = label;
  }

  function slide(direction) {
    const [a, b] = gallery.children;
    if (!b) return;
    gallery.scrollBy({
      left: direction * (b.offsetLeft - a.offsetLeft),
      behavior: reduced.matches ? "instant" : "smooth"
    });
  }
  if (gallery && controls) {
    previous.addEventListener("click", () => slide(-1));
    next.addEventListener("click", () => slide(1));
    gallery.addEventListener("scroll", updateGallery, { passive: true });
    addEventListener("resize", updateGallery);
    updateGallery();
  }

  const progress = document.querySelector(".home-progress");
  const layout = document.querySelector(".location-layout");
  const map = layout?.querySelector(".location-map");
  const stops = Array.from(layout?.querySelectorAll("li") ?? []);
  const cursor = map?.querySelector(".unit-cursor");
  const roads = Array.from(map?.querySelectorAll(".unit-progress path") ?? [], path => ({
    path, length: path.getTotalLength()
  }));
  const clamp = n => Math.max(0, Math.min(1, n));
  let frame;

  function render() {
    frame = null;
    const total = document.documentElement.scrollHeight - innerHeight;
    progress.style.transform = `scaleX(${total > 0 ? clamp(scrollY / total) : 1})`;
    if (!roads.length) return;
    const bounds = layout.getBoundingClientRect();
    if (!layout.classList.contains("is-navigating") || bounds.bottom < 0 || bounds.top > innerHeight) return;

    const top = map.offsetWidth === layout.offsetWidth ? map.offsetHeight : 0;
    const center = (innerHeight + top) / 2;
    const centers = stops.map(stop => {
      const rect = stop.getBoundingClientRect();
      return rect.top + rect.height / 2;
    });
    const active = Math.min(roads.length - 1, Math.max(0, centers.findLastIndex(y => y <= center)));
    const fraction = clamp((center - centers[active]) / (centers[active + 1] - centers[active]));
    const road = roads[active];
    const point = road.path.getPointAtLength(road.length * fraction);
    cursor.setAttribute("transform", `translate(${point.x} ${point.y})`);
    roads.forEach(({ path, length }, i) => {
      path.style.strokeDasharray = length;
      path.style.strokeDashoffset = length * (1 - clamp(active + fraction - i));
    });
  }

  function schedule() {
    if (!frame) frame = requestAnimationFrame(render);
  }

  function configureMap() {
    schedule();
    if (!roads.length) return;
    const enoughSpace = map.offsetWidth < layout.offsetWidth || innerHeight - map.offsetHeight > 270;
    layout.classList.toggle("is-navigating", !reduced.matches && enoughSpace);
    roads.forEach(({ path }) => path.removeAttribute("style"));
  }

  reduced.addEventListener("change", configureMap);
  addEventListener("scroll", schedule, { passive: true });
  addEventListener("resize", configureMap);
  configureMap();
  function finishLoading() {
    progress.classList.add("ready");
    schedule();
  }
  if (document.readyState === "complete") finishLoading();
  else addEventListener("load", finishLoading, { once: true });

  if ("IntersectionObserver" in window) {
    const observer = new IntersectionObserver(entries => {
      for (const entry of entries) {
        if (!entry.isIntersecting) continue;
        entry.target.classList.replace("home-pending", "home-enter");
        observer.unobserve(entry.target);
      }
    }, { rootMargin: "50px" });
    document.querySelectorAll(".instagram-feed, .locations, .institution-about, .institution-training, .institution-explore, .coach-grid article, .institution-instagram").forEach(section => {
      section.classList.add("home-pending");
      observer.observe(section);
    });
  }
})();
