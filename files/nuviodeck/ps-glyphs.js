// PlayStation glyphs for the player overlay (display only; the button mapping is unchanged). controller-pc patch.
const PS_COLORS = { A: "#7CB2E8", B: "#FF6B6B", X: "#E88CE0", Y: "#40D9B0" };
function psFaceGlyph(glyph) {
  const c = PS_COLORS[glyph];
  const shape = {
    A: `<path d="M1.5 1.5L8.5 8.5M8.5 1.5L1.5 8.5" stroke="${c}" stroke-width="1.7" stroke-linecap="round"/>`,
    B: `<circle cx="5" cy="5" r="3.9" stroke="${c}" stroke-width="1.7" fill="none"/>`,
    X: `<rect x="1.3" y="1.3" width="7.4" height="7.4" stroke="${c}" stroke-width="1.7" fill="none"/>`,
    Y: `<path d="M5 1.2L8.9 8.3H1.1Z" stroke="${c}" stroke-width="1.6" stroke-linejoin="round" fill="none"/>`,
  }[glyph];
  return `<span class="xbox-glyph-circle ps-glyph" style="background:transparent;box-shadow:inset 0 0 0 1.75px ${c}"><svg width="10" height="10" viewBox="0 0 10 10" fill="none">${shape}</svg></span>`;
}
const PS_NAMES = { LB: "L1", RB: "R1", LT: "L2", RT: "R2", LS: "L3", RS: "R3" };
function renderXboxGlyphHtml(glyph) {
  switch (glyph) {
    case "A": case "B": case "X": case "Y":
      return psFaceGlyph(glyph);
    case "LB/RB":
      return '<span class="xbox-glyph-bumper-pair"><span class="xbox-glyph-bumper">L1</span><span class="xbox-glyph-bumper">R1</span></span>';
    case "LT/RT":
      return '<span class="xbox-glyph-bumper-pair"><span class="xbox-glyph-trigger">L2</span><span class="xbox-glyph-trigger">R2</span></span>';
    case "LB": case "RB":
      return `<span class="xbox-glyph-bumper">${PS_NAMES[glyph]}</span>`;
    case "LT": case "RT":
      return `<span class="xbox-glyph-trigger">${PS_NAMES[glyph]}</span>`;
    case "LS": case "RS":
      return `<span class="xbox-glyph-circle" style="font-size:9.5px">${PS_NAMES[glyph]}</span>`;
    case "View":
      return '<span class="xbox-glyph-bumper" title="Create">CREATE</span>';
    case "Menu":
      return '<span class="xbox-glyph-bumper" title="Options">OPTIONS</span>';
    default:
      return renderXboxGlyphHtmlStock(glyph);
  }
}
