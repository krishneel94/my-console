// Marks the link visited (sites like One Pace show watched episodes that way), then asks VideoLinks.exe to start mpv.
// If that fails, the link opens in the tab as it would have.
chrome.runtime.onMessage.addListener((m, sender) => {
  chrome.history.addUrl({ url: m.url });
  chrome.runtime.sendNativeMessage('com.my_console.video', { url: m.url }, r => {
    if (chrome.runtime.lastError || !r || !r.ok) chrome.tabs.update(sender.tab.id, { url: m.url });
  });
});
