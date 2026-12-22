// A click on a video link (.mkv/.mp4/..., Pixeldrain files and lists, One Pace's /go/ links) goes to mpv instead of
// the page. The helper checks the link first and hands it back if it doesn't play, so then the page opens as usual.
const isVideo = u => u.protocol === 'https:' && (
  (u.hostname === 'onepace.net' && u.pathname.startsWith('/go/')) ||
  (/^pixeldrain\.(net|com)$/.test(u.hostname) && /^\/(u|l|api\/file)\/\w+/.test(u.pathname)) ||
  /\.(mkv|mp4|webm|m4v|mov|avi)$/i.test(u.pathname));
document.addEventListener('click', e => {
  if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.shiftKey || e.altKey || e.metaKey) return;
  const a = e.target.closest && e.target.closest('a[href]');
  if (!a) return;
  let u; try { u = new URL(a.href, location.href); } catch { return; }
  if (!isVideo(u)) return;
  e.preventDefault(); e.stopImmediatePropagation();
  chrome.runtime.sendMessage({ url: u.href });
}, true);
