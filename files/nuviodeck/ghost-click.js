// Something sends fake mouse input in the top-left corner with controller use (moves, and a press with each button);
// it switched the player out of controller mode and pulled focus off the highlighted item. Ignore input there.
(() => {
  const ghost = e => e.isTrusted && e.clientX < 24 && e.clientY < 24;
  ["pointermove", "mousemove", "pointerdown", "mousedown", "pointerup", "mouseup", "click"].forEach(t =>
    window.addEventListener(t, e => { if (ghost(e)) { e.stopImmediatePropagation(); e.preventDefault(); } }, true));
})();
