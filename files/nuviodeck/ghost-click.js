// NuvioDeck sends a fake mouse press at (0,0) with each controller button; it pulled focus off the highlighted item.
(() => {
  let lastMove = 0;
  window.addEventListener("pointermove", e => { if (e.clientX || e.clientY) lastMove = Date.now(); }, true);
  const ghost = e => e.isTrusted && !e.clientX && !e.clientY && state.isControllerActive && Date.now() - lastMove > 1000;
  ["pointerdown", "mousedown", "pointerup", "mouseup", "click"].forEach(t =>
    window.addEventListener(t, e => { if (ghost(e)) { e.stopImmediatePropagation(); e.preventDefault(); } }, true));
})();
