(() => {
  const field = document.querySelector(".legend-hero");
  const pieces = field.querySelector(".legend-play");
  const motion = matchMedia("(hover: hover) and (pointer: fine) and (prefers-reduced-motion: no-preference)");

  function center() {
    pieces.style.translate = "";
  }

  field.addEventListener("pointermove", event => {
    if (!motion.matches || event.pointerType !== "mouse") return;
    const rect = field.getBoundingClientRect();
    const x = (event.clientX - rect.left) / rect.width - .5;
    const y = (event.clientY - rect.top) / rect.height - .5;
    pieces.style.translate = `${x * 36}px ${y * 28}px`;
  });
  field.addEventListener("pointerleave", center);
  motion.addEventListener("change", center);
})();
