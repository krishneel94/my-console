// A click on a video link (One Pace's episode links, Pixeldrain files, .mkv/.mp4/...) goes to mpv instead of the page.
const isVideo = u => u.protocol === 'https:' && (
  (u.hostname === 'onepace.net' && u.pathname.startsWith('/go/')) ||
  (/^pixeldrain\.(net|com)$/.test(u.hostname) && /^\/(u|api\/file)\/\w+/.test(u.pathname)) ||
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
