(() => {
  const story = document.querySelector(".training-story");
  if (!story) return;
  const stage = story.querySelector(".training-stage");
  const pitch = stage.querySelector(".training-pitch");
  const scenes = stage.querySelectorAll(".training-scene");
  const steps = story.querySelector(".training-steps").children;
  const motion = matchMedia("(prefers-reduced-motion: no-preference) and (min-height: 500px)");
  const routes = Array.from(scenes, (scene, index) => {
    const path = scene.querySelector("path[id]");
    return path && { index, path, marker: path.nextElementSibling, length: path.getTotalLength() };
  }).filter(Boolean);
  const clamp = value => Math.max(0, Math.min(1, value));
  let frame;

  function render() {
    frame = null;
    const bounds = story.getBoundingClientRect();
    if (bounds.bottom < 0 || bounds.top > innerHeight) return;

    // No celular, o campo ocupa a parte superior da tela.
    const offset = steps[0].getBoundingClientRect().top - bounds.top;
    const center = (innerHeight + offset) / 2;
    const positions = Array.from(steps, step => {
      const rect = step.getBoundingClientRect();
      return (center - rect.top) / rect.height - .5;
    });
    scenes.forEach((scene, index) => {
      let distance = positions[index];
      if (index === 0) distance = Math.max(0, distance);
      if (index === scenes.length - 1) distance = Math.min(0, distance);
      const opacity = clamp((.65 - Math.abs(distance)) / .3);
      scene.style.opacity = opacity;
      scene.style.transform = `translateY(${-Math.max(-1, Math.min(1, distance)) * 65}px) scale(${.75 + opacity * .25})`;
    });
    routes.forEach(({ index, path, marker, length }) => {
      const progress = clamp((positions[index] + .4) / .8);
      const point = path.getPointAtLength(length * progress);
      marker.setAttribute("transform", `translate(${point.x} ${point.y})`);
      path.style.strokeDashoffset = -length * progress;
    });
    const tilt = positions.length > 2 ? clamp(positions[0] + .15) - clamp(positions.at(-2)) : 0;
    pitch.style.transform = `perspective(1200px) rotateX(${24 * tilt}deg) rotate(${tilt * -4}deg)`;
  }

  function schedule() {
    if (!frame) frame = requestAnimationFrame(render);
  }

  function configure() {
    story.classList.toggle("is-scrolling", motion.matches);
    if (motion.matches) {
      addEventListener("scroll", schedule, { passive: true });
      addEventListener("resize", schedule);
      schedule();
    } else {
      removeEventListener("scroll", schedule);
      removeEventListener("resize", schedule);
      cancelAnimationFrame(frame);
      frame = null;
      pitch.removeAttribute("style");
      scenes.forEach(scene => scene.removeAttribute("style"));
    }
  }

  motion.addEventListener("change", configure);
  configure();
})();
